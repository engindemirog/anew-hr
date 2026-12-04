/** A problem answer of the API: its stable code (translated by the web app) and field errors. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string | undefined,
    readonly errors: Record<string, string[]> = {},
  ) {
    super(code ?? `status ${status}`);
  }
}

export type ContinueResult = { kind: 'continued' } | { kind: 'ended' } | { kind: 'none' };

export interface ApiClient {
  request<T>(path: string, init?: { method?: string; body?: unknown }): Promise<T>;
  /** Exchanges the session cookie for a new access token; concurrent callers share one exchange. */
  continueSession(): Promise<ContinueResult>;
  setAccessToken(token: string | null): void;
  /** Called when a signed-in call finds the session over (ended, expired or replaced). */
  onSessionEnded(listener: () => void): void;
}

export const SESSION_URL = '/api/v1/auth/session';

/** The name of the browser-wide lock that serialises session exchanges across tabs. */
export const SESSION_LOCK = 'anewhr-session';

/**
 * Runs the exchange under a browser-wide lock where the browser has one (Web Locks API): tabs that
 * start together then exchange one after another, each with the cookie the previous one left, so a
 * restored set of tabs never presents a replaced token (review round 1, M-2). Without the API the
 * exchange runs as before.
 */
function underSessionLock<T>(work: () => Promise<T>): Promise<T> {
  const locks = typeof navigator === 'undefined' ? undefined : navigator.locks;
  return locks ? (locks.request(SESSION_LOCK, work) as Promise<T>) : work();
}

async function problemOf(response: Response): Promise<ApiError> {
  try {
    const body = (await response.json()) as { code?: string; errors?: Record<string, string[]> };
    return new ApiError(response.status, body.code, body.errors ?? {});
  } catch {
    return new ApiError(response.status, undefined);
  }
}

/**
 * The access token is held in memory only; the single-use session token stays in an HttpOnly
 * cookie the script never sees (docs/security.md). A call refused for lack of a session continues
 * the session once and retries (spec 0002, AC-6).
 */
export function createApiClient(): ApiClient {
  let accessToken: string | null = null;
  let inFlight: Promise<ContinueResult> | null = null;
  const endedListeners: Array<() => void> = [];

  async function send(path: string, method: string, body: unknown): Promise<Response> {
    const headers: Record<string, string> = { Accept: 'application/json' };
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    if (accessToken) headers.Authorization = `Bearer ${accessToken}`;
    try {
      return await fetch(path, {
        method,
        headers,
        body: body === undefined ? undefined : JSON.stringify(body),
        credentials: 'same-origin',
      });
    } catch {
      throw new ApiError(0, 'network');
    }
  }

  async function exchange(): Promise<ContinueResult> {
    const response = await send(SESSION_URL, 'POST', undefined);
    if (response.ok) {
      accessToken = ((await response.json()) as { accessToken: string }).accessToken;
      return { kind: 'continued' };
    }
    accessToken = null;
    const problem = await problemOf(response);
    if (problem.status === 401) {
      return problem.code === 'auth.session-ended' ? { kind: 'ended' } : { kind: 'none' };
    }
    throw problem;
  }

  const client: ApiClient = {
    async request<T>(path: string, init: { method?: string; body?: unknown } = {}): Promise<T> {
      const method = init.method ?? 'GET';
      const hadToken = accessToken !== null;
      let response = await send(path, method, init.body);
      if (response.status === 401 && hadToken) {
        const problem = await problemOf(response);
        if (problem.code === 'auth.session-ended') {
          // The server ended the session (signed out elsewhere, or reused token): back to Sign in (M-3).
          accessToken = null;
          endedListeners.forEach((listener) => listener());
          throw problem;
        }
        if (problem.code !== 'auth.session-required') throw problem;
        const result = await client.continueSession();
        if (result.kind !== 'continued') {
          endedListeners.forEach((listener) => listener());
          throw problem;
        }
        response = await send(path, method, init.body);
      }
      if (!response.ok) throw await problemOf(response);
      return (response.status === 204 ? undefined : await response.json()) as T;
    },
    continueSession() {
      inFlight ??= underSessionLock(exchange).finally(() => {
        inFlight = null;
      });
      return inFlight;
    },
    setAccessToken(token) {
      accessToken = token;
    },
    onSessionEnded(listener) {
      endedListeners.push(listener);
    },
  };
  return client;
}
