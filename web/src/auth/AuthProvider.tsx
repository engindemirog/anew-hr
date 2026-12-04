import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { ApiError, createApiClient, type ApiClient } from './apiClient';
import { AuthContext, type Auth, type AuthState, type CurrentUser } from './useAuth';

export const SETUP_URL = '/api/v1/setup';
export const SIGN_IN_URL = '/api/v1/auth/sign-in';
export const SIGN_OUT_URL = '/api/v1/auth/sign-out';
export const ME_URL = '/api/v1/auth/me';

/**
 * On start: a fresh installation opens Setup; otherwise the session cookie is exchanged, so a
 * reload stays signed in (spec 0002, AC-6). The start-up runs once even under StrictMode: the
 * session token is single-use, and a second exchange of the same token would end the session.
 */
export function AuthProvider({ children, api: given }: { children: ReactNode; api?: ApiClient }) {
  const [api] = useState(() => given ?? createApiClient());
  const [state, setState] = useState<AuthState>({ kind: 'checking' });
  const [attempt, setAttempt] = useState(0);
  const started = useRef(-1);

  useEffect(() => {
    api.onSessionEnded(() => {
      api.setAccessToken(null);
      setState({ kind: 'signed-out', notice: 'session-ended' });
    });
  }, [api]);

  useEffect(() => {
    if (started.current === attempt) return;
    started.current = attempt;
    void (async () => {
      try {
        const setup = await api.request<{ setupRequired: boolean }>(SETUP_URL);
        if (setup.setupRequired) {
          setState({ kind: 'setup-required' });
          return;
        }
        const result = await api.continueSession();
        if (result.kind !== 'continued') {
          setState({ kind: 'signed-out', notice: result.kind === 'ended' ? 'session-ended' : undefined });
          return;
        }
        setState({ kind: 'signed-in', user: await api.request<CurrentUser>(ME_URL) });
      } catch {
        setState({ kind: 'unavailable' });
      }
    })();
  }, [api, attempt]);

  const signIn = useCallback(
    async (email: string, password: string) => {
      const started = await api.request<{ accessToken: string }>(SIGN_IN_URL, { method: 'POST', body: { email, password } });
      api.setAccessToken(started.accessToken);
      setState({ kind: 'signed-in', user: await api.request<CurrentUser>(ME_URL) });
    },
    [api],
  );

  const signOut = useCallback(async () => {
    try {
      await api.request(SIGN_OUT_URL, { method: 'POST' });
    } catch (error) {
      // A session the server already ended is signed out. Any other failure leaves the session alive
      // on the server, so the person stays signed in and is told to try again (review round 1, L-6).
      if (!(error instanceof ApiError && error.status === 401)) throw error;
    }
    api.setAccessToken(null);
    setState({ kind: 'signed-out', notice: undefined });
  }, [api]);

  const setupCompleted = useCallback(() => setState({ kind: 'signed-out', notice: 'setup-done' }), []);
  const retry = useCallback(() => {
    setState({ kind: 'checking' });
    setAttempt((value) => value + 1);
  }, []);

  const auth = useMemo<Auth>(() => ({ state, api, signIn, signOut, setupCompleted, retry }), [state, api, signIn, signOut, setupCompleted, retry]);
  return <AuthContext.Provider value={auth}>{children}</AuthContext.Provider>;
}
