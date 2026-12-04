import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { ApiError, createApiClient, type ApiClient } from './apiClient';
import { AuthContext, type Auth, type AuthState, type CurrentUser, type EnrolmentConfirmed, type SecondFactorAnswer } from './useAuth';

export const SETUP_URL = '/api/v1/setup';
export const SIGN_IN_URL = '/api/v1/auth/sign-in';
export const SIGN_OUT_URL = '/api/v1/auth/sign-out';
export const ME_URL = '/api/v1/auth/me';
export const SECOND_FACTOR_URL = '/api/v1/auth/second-factor';

/** A started sign-in: its stage says whether a second step is still due (spec 0004). */
interface Started {
  accessToken: string;
  stage?: 'Complete' | 'PendingSecondFactor' | 'PendingEnrolment';
}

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
      const started = await api.request<Started>(SIGN_IN_URL, { method: 'POST', body: { email, password } });
      api.setAccessToken(started.accessToken);
      if (started.stage === 'PendingSecondFactor') {
        setState({ kind: 'second-factor' });
        return;
      }
      if (started.stage === 'PendingEnrolment') {
        setState({ kind: 'enrolment' });
        return;
      }
      setState({ kind: 'signed-in', user: await api.request<CurrentUser>(ME_URL) });
    },
    [api],
  );

  const verifySecondFactor = useCallback(
    async (answer: SecondFactorAnswer) => {
      const started = await api.request<Started>(SECOND_FACTOR_URL, { method: 'POST', body: answer });
      api.setAccessToken(started.accessToken);
      setState({ kind: 'signed-in', user: await api.request<CurrentUser>(ME_URL) });
    },
    [api],
  );

  const enrolmentConfirmed = useCallback(
    (confirmed: EnrolmentConfirmed) => {
      if (confirmed.accessToken) api.setAccessToken(confirmed.accessToken);
      setState({ kind: 'recovery-codes', codes: confirmed.recoveryCodes });
    },
    [api],
  );

  const recoveryCodesSaved = useCallback(async () => {
    setState({ kind: 'signed-in', user: await api.request<CurrentUser>(ME_URL) });
  }, [api]);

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
  const accountReady = useCallback(() => setState({ kind: 'signed-out', notice: 'account-ready' }), []);
  const retry = useCallback(() => {
    setState({ kind: 'checking' });
    setAttempt((value) => value + 1);
  }, []);

  const auth = useMemo<Auth>(
    () => ({ state, api, signIn, verifySecondFactor, enrolmentConfirmed, recoveryCodesSaved, signOut, setupCompleted, accountReady, retry }),
    [state, api, signIn, verifySecondFactor, enrolmentConfirmed, recoveryCodesSaved, signOut, setupCompleted, accountReady, retry],
  );
  return <AuthContext.Provider value={auth}>{children}</AuthContext.Provider>;
}
