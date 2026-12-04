import { http, HttpResponse } from 'msw';
import { SESSION_URL } from '../auth/apiClient';
import { ME_URL, SETUP_URL, SIGN_IN_URL, SIGN_OUT_URL } from '../auth/AuthProvider';
import type { CurrentUser } from '../auth/useAuth';
import { USERS_URL } from '../pages/UsersPage';

export const ada: CurrentUser = { fullName: 'Ada Admin', email: 'ada@acme.test', role: 'Admin', organizationName: 'Acme' };
export const sam: CurrentUser = { fullName: 'Sam Staff', email: 'sam@acme.test', role: 'Employee', organizationName: 'Acme' };

export const problem = (status: number, code: string, errors?: Record<string, string[]>) =>
  HttpResponse.json({ status, title: code, code, ...(errors ? { errors } : {}) }, { status });

export const setupRequired = (required: boolean) => http.get(SETUP_URL, () => HttpResponse.json({ setupRequired: required }));

/** No session cookie: the default for a first visit. */
export const noSession = () => http.post(SESSION_URL, () => problem(401, 'auth.session-required'));
export const sessionEnded = () => http.post(SESSION_URL, () => problem(401, 'auth.session-ended'));

/** A session cookie that continues; each exchange issues a new access token. */
export function sessionContinues() {
  let issued = 0;
  return http.post(SESSION_URL, () => HttpResponse.json({ accessToken: `access-${++issued}`, expiresAt: '2026-12-04T10:00:00Z' }));
}

export const signInSucceeds = () => http.post(SIGN_IN_URL, () => HttpResponse.json({ accessToken: 'access-0', expiresAt: '2026-12-04T10:00:00Z' }));
export const signInFails = (status: number, code: string, errors?: Record<string, string[]>) => http.post(SIGN_IN_URL, () => problem(status, code, errors));

export const meReturns = (user: CurrentUser) => http.get(ME_URL, () => HttpResponse.json(user));
export const signOutSucceeds = () => http.post(SIGN_OUT_URL, () => new HttpResponse(null, { status: 204 }));
export const usersReturn = (users: Array<{ id: string; fullName: string; email: string; role: string }>) =>
  http.get(USERS_URL, () => HttpResponse.json({ users }));

export const authDefaults = [setupRequired(false), noSession(), signOutSucceeds()];
