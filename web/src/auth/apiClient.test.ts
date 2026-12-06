import { delay, http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { server } from '../test/server';
import { createApiClient, SESSION_LOCK, SESSION_URL } from './apiClient';

/** A minimal Web Locks stand-in: requests for one name run one after another, as in a browser. */
function serialisingLocks() {
  const names: string[] = [];
  let queue: Promise<unknown> = Promise.resolve();
  return {
    names,
    locks: {
      request<T>(name: string, work: () => Promise<T>): Promise<T> {
        names.push(name);
        const run = queue.then(work, work);
        queue = run.catch(() => undefined);
        return run;
      },
    },
  };
}

describe('session exchange across tabs (spec 0002, AC-6; review round 1, M-2)', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('two tabs starting together exchange one after another under the browser-wide lock', async () => {
    const { names, locks } = serialisingLocks();
    vi.stubGlobal('navigator', { ...navigator, locks });
    let running = 0;
    let mostAtOnce = 0;
    server.use(
      http.post(SESSION_URL, async () => {
        mostAtOnce = Math.max(mostAtOnce, ++running);
        await delay(20);
        running--;
        return HttpResponse.json({ accessToken: 'access' });
      }),
    );

    const firstTab = createApiClient();
    const secondTab = createApiClient();
    const results = await Promise.all([firstTab.continueSession(), secondTab.continueSession()]);

    expect(results).toEqual([{ kind: 'continued' }, { kind: 'continued' }]);
    expect(names).toEqual([SESSION_LOCK, SESSION_LOCK]);
    expect(mostAtOnce).toBe(1);
  });

  it('still exchanges where the browser has no Web Locks API', async () => {
    vi.stubGlobal('navigator', { ...navigator, locks: undefined });
    server.use(http.post(SESSION_URL, () => HttpResponse.json({ accessToken: 'access' })));

    expect(await createApiClient().continueSession()).toEqual({ kind: 'continued' });
  });
});

describe('forms and files (spec 0015)', () => {
  it('sends a form as multipart with its own boundary, never as JSON', async () => {
    let contentType: string | null = null;
    let body = '';
    server.use(
      http.post('/api/v1/upload-probe', async ({ request }) => {
        contentType = request.headers.get('Content-Type');
        body = await request.text();
        return HttpResponse.json({ ok: true });
      }),
    );
    const form = new FormData();
    form.append('file', new File(['%PDF-1.4'], 'cv.pdf', { type: 'application/pdf' }));

    await createApiClient().request('/api/v1/upload-probe', { method: 'POST', body: form });

    expect(contentType).toMatch(/^multipart\/form-data; boundary=/);
    expect(body).toContain('name="file"');
    expect(body).toContain('%PDF-1.4');
  });

  it('answers a file with the name the server gave it, and a refusal as an ApiError', async () => {
    server.use(
      http.get('/api/v1/file-probe', () =>
        new HttpResponse('bytes', { headers: { 'Content-Disposition': "attachment; filename=A-0001-cv.pdf; filename*=UTF-8''A-0001-cv.pdf" } }),
      ),
      http.get('/api/v1/file-refused', () => HttpResponse.json({ code: 'cvs.retention-ended' }, { status: 409 })),
    );
    const client = createApiClient();

    const { blob, fileName } = await client.requestFile('/api/v1/file-probe');
    expect(fileName).toBe('A-0001-cv.pdf');
    expect(blob.size).toBe(5);
    await expect(client.requestFile('/api/v1/file-refused')).rejects.toMatchObject({ status: 409, code: 'cvs.retention-ended' });
  });

  it('posts a body for a file made on request (spec 0021) and hands back the answer headers', async () => {
    const seen: Array<{ method: string; body: unknown; type: string | null }> = [];
    server.use(
      http.post('/api/v1/file-made', async ({ request }) => {
        seen.push({ method: request.method, body: await request.json(), type: request.headers.get('Content-Type') });
        return new HttpResponse('a,b;\n', { headers: { 'Content-Disposition': 'attachment; filename=POZ-2026-001_2026-12-06.csv', 'X-Export-Rows': '3' } });
      }),
    );
    const client = createApiClient();

    const { blob, fileName, headers } = await client.requestFile('/api/v1/file-made', { method: 'POST', body: { separator: 'Comma' } });

    expect(seen).toEqual([{ method: 'POST', body: { separator: 'Comma' }, type: expect.stringContaining('application/json') }]);
    expect(fileName).toBe('POZ-2026-001_2026-12-06.csv');
    expect(blob.size).toBe(5);
    expect(headers.get('X-Export-Rows')).toBe('3');
  });
});
