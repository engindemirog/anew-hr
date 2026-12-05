import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import { aCriterion, aPosition, aSuggestion, aSuggestionRun, hilal, meReturns, mert, positionOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { SuggestionRun } from './criteriaSuggestionApi';
import { POSITIONS_URL, type PositionDetails } from './positionBadges';

const URL = `${POSITIONS_URL}/p-1/criteria-suggestions`;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T15:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

const dateTime = (iso: string, language = 'en') => new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));

function show(
  person: CurrentUser = sena,
  { position = {}, latest = aSuggestionRun(), nextRuns = [], before = [] }: { position?: Partial<PositionDetails>; latest?: SuggestionRun | null; nextRuns?: SuggestionRun[]; before?: Parameters<typeof server.use> } = {},
) {
  const organization = positionOrganization({ positions: [aPosition(position)], suggestions: { 'p-1': latest }, nextRuns });
  server.use(sessionContinues(), meReturns(person), ...before, ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/positions/p-1' });
  return { ...rendered, organization, user: userEvent.setup() };
}

const card = () => document.querySelector<HTMLElement>('.suggestions-card');
const rows = () => Array.from(card()?.querySelectorAll<HTMLElement>('.suggestion-row') ?? []);
const texts = () => rows().map((row) => row.querySelector('.criterion-text')?.textContent);
const heading = () => card()!.querySelector<HTMLElement>('h3')!;
const status = () => document.querySelector<HTMLElement>('.suggestions-status')!;
const criteriaTexts = () => Array.from(document.querySelectorAll('.criteria-list .criterion-text'), (e) => e.textContent);

async function cardNamed(name: string | RegExp) {
  await waitFor(() => expect(card()).not.toBeNull());
  await waitFor(() => expect(card()).toHaveAccessibleName(name));
  return card()!;
}

/** The engine is unavailable: 503 with its reason, as the API answers. */
const unavailable = (reason: string) => http.post(URL, () => HttpResponse.json({ status: 503, title: 'engine-unavailable', code: 'engine-unavailable', reason }, { status: 503 }));

describe('Engine suggestions card (spec 0014, AC-1, AC-3, AC-10)', () => {
  it('shows the newest answer under the Criteria card: heading with the count, model and time, each row with text, type, pill, note and passage, and the notice', async () => {
    const { container } = show(sena, { latest: aSuggestionRun({ setAsideCount: 2 }) });

    const region = await cardNamed('Engine suggestions · 3 to review');
    expect(region.tagName).toBe('SECTION');
    expect(within(region).getByText(`Suggested by Claude Opus 5.5 · ${dateTime('2026-12-05T14:02:00Z')}`)).toBeInTheDocument();
    expect(within(region).getByText('2 suggestions were set aside: their passage is not in the posting or they break the criterion rules.')).toBeInTheDocument();
    expect(texts()).toEqual(['5+ years backend', 'PostgreSQL', 'English B2+']);
    expect(rows().map((row) => row.querySelector('.criterion-type-badge')?.textContent)).toEqual(['Must-have', 'Nice-to-have', 'Must-have']);
    expect(rows().map((row) => row.querySelector('.engine-suggestion-pill')?.textContent)).toEqual(['Engine suggestion', 'Engine suggestion', 'Engine suggestion']);
    expect(rows().map((row) => row.querySelector('.suggestion-note')?.textContent)).toEqual(['CV, experience section', 'Interview, technical part', 'Reference call']);
    expect(rows()[0].querySelector('.suggestion-passage')?.textContent).toBe('From the posting: “at least five years of backend development”');
    expect(within(region).getByText(/The engine only suggests\. Nothing becomes a criterion until you accept it\. Only the posting text is sent/)).toHaveClass('suggestions-notice');
    // Directly below the Criteria card.
    expect(document.querySelector('.criteria-card')?.nextElementSibling).toHaveClass('suggestions-status');
    expect(status().nextElementSibling).toBe(region);
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('names each row’s buttons after the suggestion', async () => {
    show(sena);

    await cardNamed('Engine suggestions · 3 to review');
    const names = rows().map((row) => within(row).getAllByRole('button').map((b) => b.getAttribute('aria-label')));
    expect(names[0]).toEqual(['Accept “5+ years backend”', 'Edit and accept “5+ years backend”', 'Dismiss “5+ years backend”']);
    expect(within(rows()[1]).getByRole('group', { name: 'Actions for suggestion “PostgreSQL”' })).toBeInTheDocument();
  });

  it('shows the engine’s words and the passage as written, never as markup', async () => {
    const odd = aSuggestion({ text: '<b>bold</b>', note: '<img src=x onerror=alert(1)>', passage: '<script>alert(1)</script>' });
    show(sena, { latest: aSuggestionRun({ pending: [odd] }) });

    await cardNamed('Engine suggestions · 1 to review');
    expect(rows()[0].querySelector('.criterion-text')?.textContent).toBe('<b>bold</b>');
    expect(rows()[0].querySelector('.suggestion-passage')?.textContent).toBe('From the posting: “<script>alert(1)</script>”');
    expect(rows()[0].querySelector('b, img, script')).toBeNull();
  });

  it('is not shown before anyone asked; Suggest from posting is offered', async () => {
    let answered = false;
    show(sena, {
      before: [
        http.get(URL, () => {
          answered = true;
          return HttpResponse.json({ latest: null });
        }),
      ],
    });

    expect(await screen.findByRole('button', { name: 'Suggest from posting' })).toBeInTheDocument();
    await waitFor(() => expect(answered).toBe(true));
    await waitFor(() => expect(card()).toBeNull());
    expect(document.querySelector('.suggestions-status')).not.toBeNull();
  });

  it('says when the engine found no criteria in the posting', async () => {
    show(sena, { latest: aSuggestionRun({ pending: [] }) });
    await cardNamed('Engine suggestions');
    expect(await within(card()!).findByText('The engine found no criteria in this posting.')).toBeInTheDocument();
  });

  it('says every suggestion is reviewed, counting accepted with changes as accepted', async () => {
    show(sena, { latest: aSuggestionRun({ pending: [], accepted: 3, acceptedWithChanges: 1, dismissed: 2 }) });
    await cardNamed('Engine suggestions');
    expect(await within(card()!).findByText('All suggestions are reviewed: 4 accepted, 2 dismissed.')).toBeInTheDocument();
    expect(within(card()!).queryByRole('list')).not.toBeInTheDocument();
  });

  it('shows the loading state, then the list', async () => {
    show(sena, { before: [http.get(URL, async () => { await delay(100); return HttpResponse.json({ latest: aSuggestionRun() }); })] });

    expect(await screen.findByText('Loading the engine’s suggestions…')).toBeInTheDocument();
    await cardNamed('Engine suggestions · 3 to review');
    expect(screen.queryByText('Loading the engine’s suggestions…')).not.toBeInTheDocument();
  });

  it('shows a load error and tries again from the keyboard', async () => {
    let calls = 0;
    show(sena, { before: [http.get(URL, () => (++calls === 1 ? problem(500, 'error') : HttpResponse.json({ latest: aSuggestionRun() })))] });

    expect(await screen.findByText('The engine’s suggestions could not be loaded.')).toBeInTheDocument();
    const retry = within(card()!).getByRole('button', { name: 'Try again' });
    retry.focus();
    await userEvent.keyboard('{Enter}');
    await cardNamed('Engine suggestions · 3 to review');
  });

  it('shows everything in Turkish', async () => {
    const { i18n, container } = show(sena, { latest: aSuggestionRun({ setAsideCount: 1 }) });
    await i18n.changeLanguage('tr');

    const region = await cardNamed('Motor önerileri · 3 incelenecek');
    expect(within(region).getByText(`Öneren: Claude Opus 5.5 · ${dateTime('2026-12-05T14:02:00Z', 'tr')}`)).toBeInTheDocument();
    expect(within(region).getByText('1 öneri ayrıldı: dayandığı bölüm ilanda yok ya da kriter kurallarına uymuyor.')).toBeInTheDocument();
    expect(rows()[0].querySelector('.criterion-type-badge')?.textContent).toBe('Olmazsa olmaz');
    expect(rows()[0].querySelector('.engine-suggestion-pill')?.textContent).toBe('Motor önerisi');
    expect(rows()[0].querySelector('.suggestion-passage')?.textContent).toBe('İlandan: “at least five years of backend development”');
    expect(within(rows()[0]).getByRole('button', { name: '“5+ years backend” önerisini kabul et' })).toBeInTheDocument();
    expect(within(region).getByText(/Motor yalnızca önerir\./)).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
  });

  it.each([
    ['the hiring manager', hilal, 'Draft'],
    ['HR on an open position', sena, 'Open'],
    ['HR on a closed position', mert, 'Closed'],
  ] as const)('is not shown, and not asked for, for %s', async (_, person, status) => {
    const { organization } = show(person, { position: { status } });

    expect(await screen.findByRole('region', { name: /^Criteria/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Suggest from posting' })).not.toBeInTheDocument();
    expect(card()).toBeNull();
    expect(document.querySelector('.suggestions-status')).toBeNull();
    expect(organization.requests.filter((r) => r.path.includes('criteria-suggestions'))).toEqual([]);
  });
});

describe('Asking for suggestions (spec 0014, AC-1, AC-6, AC-7, AC-10)', () => {
  it('runs with the button saying so and keeping focus, then shows and announces the answer', async () => {
    let answer: () => void = () => {};
    const gate = new Promise<void>((resolve) => (answer = resolve));
    const run = aSuggestionRun({ setAsideCount: 1 });
    const { user, organization } = show(sena, {
      latest: null,
      before: [
        http.post(URL, async ({ request }) => {
          organization.requests.push({ method: 'POST', path: URL, body: await request.json() });
          await gate;
          return HttpResponse.json({ latest: run });
        }),
      ],
    });

    const button = await screen.findByRole('button', { name: 'Suggest from posting' });
    await user.click(button);

    const running = await screen.findByRole('button', { name: 'Reading the posting… this can take a minute' });
    expect(running).toBe(button);
    expect(running).toHaveAttribute('aria-disabled', 'true');
    expect(running).toHaveAttribute('aria-busy', 'true');
    expect(running).toHaveFocus();
    expect(status()).toHaveTextContent('Reading the posting… this can take a minute');
    await user.click(running); // ignored while it runs
    answer();

    await cardNamed('Engine suggestions · 3 to review');
    expect(organization.requests).toEqual([{ method: 'POST', path: URL, body: {} }]);
    await waitFor(() => expect(status()).toHaveTextContent('3 suggestions to review. 1 suggestion was set aside'));
    expect(button).toHaveAccessibleName('Suggest from posting');
    expect(button).not.toHaveAttribute('aria-disabled');
    expect(button).toHaveFocus();
    expect(criteriaTexts()).toEqual([]);
  });

  it('announces an answer with no suggestions', async () => {
    const { user } = show(sena, { latest: null, nextRuns: [aSuggestionRun({ pending: [] })] });

    await user.click(await screen.findByRole('button', { name: 'Suggest from posting' }));

    await cardNamed('Engine suggestions');
    await waitFor(() => expect(status()).toHaveTextContent('The engine found no criteria in this posting.'));
  });

  it('asks without confirmation when nothing is left to review', async () => {
    const { user, organization } = show(sena, { latest: aSuggestionRun({ pending: [], dismissed: 1 }), nextRuns: [aSuggestionRun({ id: 'r-2' })] });

    await user.click(await screen.findByRole('button', { name: 'Suggest from posting' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await cardNamed('Engine suggestions · 3 to review');
    expect(organization.requests.map((r) => r.path)).toEqual([URL]);
  });

  it.each([
    ['NotConfigured', 'The engine is not set up. An Administrator sets up the engine provider.'],
    ['KeyRejected', 'The engine provider refused the request. Ask an Administrator to check the engine provider.'],
    ['ModelNotAvailable', 'The engine provider refused the request. Ask an Administrator to check the engine provider.'],
    ['Unreachable', 'The engine provider could not be reached. Nothing was suggested. Try again later.'],
    ['RateLimited', 'The engine provider is busy right now. Nothing was suggested. Try again later.'],
    ['TimeLimit', 'The engine took too long to answer. Nothing was suggested. Try again later.'],
    ['InvalidAnswer', 'The engine’s answer could not be used; nothing was suggested. Try again.'],
  ])('shows and announces “%s” on the card and keeps the earlier list', async (reason, message) => {
    const { user, container } = show(sena, { latest: aSuggestionRun({ pending: [], dismissed: 1 }), before: [unavailable(reason)] });

    await user.click(await screen.findByRole('button', { name: 'Suggest from posting' }));

    const alert = await within(await cardNamed('Engine suggestions')).findByRole('alert');
    expect(alert).toHaveTextContent(message);
    expect(within(card()!).getByText('All suggestions are reviewed: 0 accepted, 1 dismissed.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Suggest from posting' })).toHaveFocus();
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('shows the engine’s unavailability on a card even before any list, in Turkish', async () => {
    const { user, i18n } = show(sena, { latest: null, before: [unavailable('NotConfigured')] });
    await i18n.changeLanguage('tr');

    await user.click(await screen.findByRole('button', { name: 'İlandan öner' }));

    const alert = await within(await cardNamed('Motor önerileri')).findByRole('alert');
    expect(alert).toHaveTextContent('Motor kurulmamış. Motor sağlayıcısını bir Yönetici kurar.');
  });

  it('keeps the earlier list on a server error', async () => {
    const { user } = show(sena, { latest: aSuggestionRun({ pending: [aSuggestion()] }), before: [http.post(URL, () => problem(500, 'error'))] });

    await user.click(await screen.findByRole('button', { name: 'Suggest from posting' }));
    await user.click(await within(await screen.findByRole('dialog')).findByRole('button', { name: 'Suggest again' }));

    expect(await within(card()!).findByRole('alert')).toHaveTextContent('The suggestions could not be made. Please try again.');
    expect(texts()).toEqual(['5+ years backend']);
  });

  it('says when the position stopped being a draft meanwhile, with Reload', async () => {
    const { user, organization } = show(sena, { latest: null, before: [http.post(URL, () => problem(409, 'positions.not-draft'))] });

    await user.click(await screen.findByRole('button', { name: 'Suggest from posting' }));
    const alert = await within(await cardNamed('Engine suggestions')).findByRole('alert');
    expect(alert).toHaveTextContent('This position is no longer a draft, so no suggestions are made.');

    organization.rows()[0].status = 'Open';
    await user.click(within(card()!).getByRole('button', { name: 'Reload' }));
    await waitFor(() => expect(card()).toBeNull());
    expect(await screen.findByText('Criteria are fixed once the position is open.')).toBeInTheDocument();
  });

  it('cancels a running request when the person leaves the screen', async () => {
    let aborted = false;
    const { user } = show(sena, {
      latest: null,
      before: [
        http.post(URL, async ({ request }) => {
          await new Promise<void>((resolve) => request.signal.addEventListener('abort', () => resolve()));
          aborted = true;
          return HttpResponse.json({ latest: null });
        }),
      ],
    });

    await user.click(await screen.findByRole('button', { name: 'Suggest from posting' }));
    await screen.findByRole('button', { name: 'Reading the posting… this can take a minute' });
    await user.click(screen.getByRole('link', { name: 'Back to Positions' }));

    await waitFor(() => expect(aborted).toBe(true));
  });
});

describe('Deciding on a suggestion (spec 0014, AC-4, AC-5, AC-10)', () => {
  it('accepts a suggestion: it becomes the last criterion, marked as from the engine; the row leaves and focus goes to the next row’s Accept', async () => {
    const { user, organization } = show(sena, { position: { criteria: [aCriterion({ id: 'c-1', text: 'Docker' })], version: 7 } });

    await cardNamed('Engine suggestions · 3 to review');
    await user.click(within(rows()[0]).getByRole('button', { name: 'Accept “5+ years backend”' }));

    await cardNamed('Engine suggestions · 2 to review');
    expect(texts()).toEqual(['PostgreSQL', 'English B2+']);
    expect(criteriaTexts()).toEqual(['Docker', '5+ years backend']);
    const added = document.querySelectorAll('.criteria-list .criterion-row')[1];
    expect(added.querySelector('.criterion-origin')).toHaveTextContent('From engine suggestion');
    expect(organization.requests).toEqual([{ method: 'POST', path: `${URL}/s-1/accept`, body: { version: 7 } }]);
    await waitFor(() => expect(within(rows()[0]).getByRole('button', { name: 'Accept “PostgreSQL”' })).toHaveFocus());
    expect(status()).toHaveTextContent('“5+ years backend” added to the criteria.');
  });

  it('dismisses a suggestion: no criterion, the row leaves, focus goes to the next row’s Accept (the last row’s: to the one before)', async () => {
    const { user, organization } = show(sena);

    await cardNamed('Engine suggestions · 3 to review');
    await user.click(within(rows()[2]).getByRole('button', { name: 'Dismiss “English B2+”' }));

    await cardNamed('Engine suggestions · 2 to review');
    expect(texts()).toEqual(['5+ years backend', 'PostgreSQL']);
    expect(criteriaTexts()).toEqual([]);
    expect(organization.requests).toEqual([{ method: 'POST', path: `${URL}/s-3/dismiss`, body: {} }]);
    await waitFor(() => expect(within(rows()[1]).getByRole('button', { name: 'Accept “PostgreSQL”' })).toHaveFocus());
    expect(status()).toHaveTextContent('“English B2+” dismissed.');
  });

  it('moves focus to the card’s heading when the last suggestion is decided, and says all are reviewed', async () => {
    const { user } = show(sena, { latest: aSuggestionRun({ pending: [aSuggestion()] }) });

    await cardNamed('Engine suggestions · 1 to review');
    await user.click(within(rows()[0]).getByRole('button', { name: 'Accept “5+ years backend”' }));

    await cardNamed('Engine suggestions');
    await waitFor(() => expect(heading()).toHaveFocus());
    expect(await within(card()!).findByText('All suggestions are reviewed: 1 accepted, 0 dismissed.')).toBeInTheDocument();
  });

  it('keeps focus on the pressed button while a decision is sent and ignores a second press', async () => {
    let answer: () => void = () => {};
    const gate = new Promise<void>((resolve) => (answer = resolve));
    let sent = 0;
    const { user } = show(sena, {
      before: [
        http.post(`${URL}/:sid/dismiss`, async () => {
          sent += 1;
          await gate;
          return HttpResponse.json({ latest: aSuggestionRun({ pending: [aSuggestion({ id: 's-2', text: 'PostgreSQL' })], dismissed: 1 }) });
        }),
      ],
    });

    await cardNamed('Engine suggestions · 3 to review');
    const dismiss = within(rows()[0]).getByRole('button', { name: 'Dismiss “5+ years backend”' });
    await user.click(dismiss);
    await waitFor(() => expect(dismiss).toHaveAttribute('aria-disabled', 'true'));
    expect(dismiss).toHaveFocus();
    within(rows()[1]).getAllByRole('button').forEach((b) => expect(b).toHaveAttribute('aria-disabled', 'true'));
    await user.click(dismiss);
    await user.click(within(rows()[1]).getByRole('button', { name: 'Accept “PostgreSQL”' }));
    answer();

    await cardNamed('Engine suggestions · 1 to review');
    expect(sent).toBe(1);
  });

  it.each([
    ['positions.changed', 'Someone else changed this position meanwhile. Nothing was changed.'],
    ['positions.not-draft', 'This position is no longer a draft, so its criteria are fixed. Nothing was changed.'],
    ['criteria.limit', 'This position already has 30 criteria. Remove one to accept another.'],
    ['criteria.duplicate', 'This position already has a criterion with the same text. Nothing was added.'],
    ['criteria-suggestions.decided', 'This suggestion was already decided.'],
    ['criteria-suggestions.replaced', 'This suggestion was replaced by newer suggestions.'],
  ])('announces the refusal %s with Reload, which loads both cards again and moves focus to the heading', async (code, message) => {
    const { user, organization } = show(sena, { before: [http.post(`${URL}/:sid/accept`, () => problem(409, code))] });

    await cardNamed('Engine suggestions · 3 to review');
    await user.click(within(rows()[0]).getByRole('button', { name: 'Accept “5+ years backend”' }));

    const alert = await within(card()!).findByRole('alert');
    expect(alert).toHaveTextContent(message);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(texts()).toHaveLength(3);

    organization.runs()['p-1'] = aSuggestionRun({ id: 'r-2', pending: [aSuggestion({ id: 's-9', text: 'Go' })] });
    await user.click(within(card()!).getByRole('button', { name: 'Reload' }));
    await cardNamed('Engine suggestions · 1 to review');
    expect(texts()).toEqual(['Go']);
    await waitFor(() => expect(heading()).toHaveFocus());
    expect(within(card()!).queryByRole('alert')).not.toBeInTheDocument();
  });

  it('says a decision failed on a server error, without Reload', async () => {
    const { user } = show(sena, { before: [http.post(`${URL}/:sid/dismiss`, () => problem(500, 'error'))] });

    await cardNamed('Engine suggestions · 3 to review');
    await user.click(within(rows()[0]).getByRole('button', { name: 'Dismiss “5+ years backend”' }));

    expect(await within(card()!).findByRole('alert')).toHaveTextContent('The suggestion could not be decided. Please try again.');
    expect(within(card()!).queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument();
  });

  it('works from the keyboard alone', async () => {
    const { user } = show(sena);

    await cardNamed('Engine suggestions · 3 to review');
    within(rows()[1]).getByRole('button', { name: 'Dismiss “PostgreSQL”' }).focus();
    await user.keyboard('{Enter}');
    await cardNamed('Engine suggestions · 2 to review');
    await waitFor(() => expect(within(rows()[1]).getByRole('button', { name: 'Accept “English B2+”' })).toHaveFocus());
    await user.keyboard(' ');
    await cardNamed('Engine suggestions · 1 to review');
    expect(criteriaTexts()).toEqual(['English B2+']);
  });
});
