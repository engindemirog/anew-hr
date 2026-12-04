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
