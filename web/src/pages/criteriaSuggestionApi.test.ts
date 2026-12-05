import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ApiError, createApiClient } from '../auth/apiClient';
import { aPosition, aSuggestionRun, positionOrganization } from '../test/handlers';
import { server } from '../test/server';
import { criteriaSuggestionApi, pendingOf, suggestionsUrl, suggestionUrl, UNAVAILABLE_REASONS, unavailableReasonOf } from './criteriaSuggestionApi';

describe('criteria suggestion API (spec 0014)', () => {
  it('builds the addresses with the ids encoded', () => {
    expect(suggestionsUrl('p 1')).toBe('/api/v1/positions/p%201/criteria-suggestions');
    expect(suggestionUrl('p/1', 's 1')).toBe('/api/v1/positions/p%2F1/criteria-suggestions/s%201');
  });

  it('reads each reason of an engine-unavailable answer, and falls back to Unreachable for an unknown one', () => {
    for (const reason of UNAVAILABLE_REASONS) expect(unavailableReasonOf(new ApiError(503, 'engine-unavailable', {}, reason))).toBe(reason);
    expect(unavailableReasonOf(new ApiError(503, 'engine-unavailable', {}, 'Something'))).toBe('Unreachable');
    expect(unavailableReasonOf(new ApiError(503, 'engine-unavailable'))).toBe('Unreachable');
    expect(unavailableReasonOf(new ApiError(409, 'positions.not-draft'))).toBeUndefined();
    expect(unavailableReasonOf(new Error('x'))).toBeUndefined();
  });

  it('counts the suggestions still to review only once loaded', () => {
    expect(pendingOf({ kind: 'loading' })).toBe(0);
    expect(pendingOf({ kind: 'loaded', view: { latest: null } })).toBe(0);
    expect(pendingOf({ kind: 'loaded', view: { latest: aSuggestionRun() } })).toBe(3);
  });

  it('sends the version on accept, the edited values when given, and an empty body on dismiss and suggest', async () => {
    const position = aPosition({ version: 9 });
    const organization = positionOrganization({ positions: [position], suggestions: { 'p-1': aSuggestionRun() } });
    server.use(...organization.handlers);
    const api = createApiClient();

    await criteriaSuggestionApi.accept(api, position, 's-1');
    await criteriaSuggestionApi.accept(api, { ...position, version: 10 }, 's-2', { text: 'Postgres', type: 'Required', note: 'Interview' });
    await criteriaSuggestionApi.dismiss(api, 'p-1', 's-3');
    await criteriaSuggestionApi.suggest(api, 'p-1');

    expect(organization.requests.map((r) => r.body)).toEqual([{ version: 9 }, { version: 10, text: 'Postgres', type: 'Required', note: 'Interview' }, {}, {}]);
  });

  it('carries the reason of a 503 and fails with code aborted when the signal aborts', async () => {
    server.use(
      http.post('/api/v1/positions/p-1/criteria-suggestions', () => HttpResponse.json({ code: 'engine-unavailable', reason: 'RateLimited' }, { status: 503 })),
      http.post('/api/v1/positions/p-2/criteria-suggestions', async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );
    const api = createApiClient();

    const unavailable = await criteriaSuggestionApi.suggest(api, 'p-1').catch((e: unknown) => e);
    expect(unavailable).toMatchObject({ status: 503, code: 'engine-unavailable', reason: 'RateLimited' });

    const controller = new AbortController();
    const running = criteriaSuggestionApi.suggest(api, 'p-2', controller.signal).catch((e: unknown) => e);
    controller.abort();
    expect(await running).toMatchObject({ status: 0, code: 'aborted' });
  });
});
