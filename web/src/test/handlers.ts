import { http, HttpResponse } from 'msw';
import { SESSION_URL } from '../auth/apiClient';
import { ME_URL, SECOND_FACTOR_URL, SETUP_URL, SIGN_IN_URL, SIGN_OUT_URL } from '../auth/AuthProvider';
import type { CurrentUser } from '../auth/useAuth';
import { ENROLMENT_CONFIRM_URL, ENROLMENT_URL } from '../pages/EnrolPage';
import { SECOND_FACTOR_DISABLE_URL, SECOND_FACTOR_STATUS_URL } from '../pages/SecurityPage';
import { USERS_URL } from '../pages/UsersPage';
import { LANGUAGES_URL } from '../i18n/LanguagesProvider';
import { BUILT_IN_LANGUAGES, type LanguageInfo } from '../i18n/useLanguages';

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
export const usersReturn = (users: Array<{ id: string; fullName: string; email: string; role: string; status?: string }>) =>
  http.get(USERS_URL, () => HttpResponse.json({ users }));

export const authDefaults = [setupRequired(false), noSession(), signOutSucceeds()];

// Spec 0004: the second factor.
export const recoveryCodes = ['0A1B2-C3D4E', '5F6G7-H8J9K', 'MNPQR-STVWX', '23456-789AB', 'CDEFG-HJKMN', 'PQRST-VWXYZ', '01234-56789', 'ABCDE-FGHJK', 'QRSTV-WXYZ0', '98765-43210'];
export const enrolmentKey = { key: 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ', link: 'otpauth://totp/ANEW%20HR:ada?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ', qrCodeSvg: '<svg xmlns="http://www.w3.org/2000/svg"></svg>' }; // gitleaks:allow RFC 6238 test seed in base32, not a credential

export const signInPending = (stage: 'PendingSecondFactor' | 'PendingEnrolment') =>
  http.post(SIGN_IN_URL, () => HttpResponse.json({ accessToken: 'pending-0', expiresAt: '2026-12-04T10:00:00Z', stage }));

/** The code step: accepts this code (or any recovery code) and refuses others with auth.invalid-code. */
export const codeStep = (accepted = '123456') =>
  http.post(SECOND_FACTOR_URL, async ({ request }) => {
    const body = (await request.json()) as { code?: string; recoveryCode?: string };
    return body.code === accepted || (body.recoveryCode && recoveryCodes.includes(body.recoveryCode.toUpperCase()))
      ? HttpResponse.json({ accessToken: 'access-1', expiresAt: '2026-12-04T10:00:00Z', stage: 'Complete' })
      : problem(401, 'auth.invalid-code');
  });
export const codeStepFails = (status: number, code: string) => http.post(SECOND_FACTOR_URL, () => problem(status, code));

export const enrolmentStarts = () => http.post(ENROLMENT_URL, () => HttpResponse.json(enrolmentKey));
export const enrolmentStartFails = () => http.post(ENROLMENT_URL, () => HttpResponse.error());

/** Confirmation accepting this code; at sign-in it also hands out the session's access token. */
export const enrolmentConfirms = ({ accepted = '123456', atSignIn = true } = {}) =>
  http.post(ENROLMENT_CONFIRM_URL, async ({ request }) => {
    const body = (await request.json()) as { code?: string };
    if (body.code !== accepted) return problem(401, 'auth.invalid-code');
    return HttpResponse.json({ recoveryCodes, ...(atSignIn ? { accessToken: 'access-1', expiresAt: '2026-12-04T10:00:00Z', stage: 'Complete' } : {}) });
  });

export const securityStatus = (status: { enabled: boolean; mandatory: boolean; recoveryCodesLeft: number }) =>
  http.get(SECOND_FACTOR_STATUS_URL, () => HttpResponse.json(status));
export const disableAccepts = (accepted = '123456') =>
  http.post(SECOND_FACTOR_DISABLE_URL, async ({ request }) => {
    const body = (await request.json()) as { code?: string };
    return body.code === accepted ? new HttpResponse(null, { status: 204 }) : problem(401, 'auth.invalid-code');
  });

// Spec 0006: the organization's languages.
export const languagesReturn = (languages: LanguageInfo[] = BUILT_IN_LANGUAGES) => http.get(LANGUAGES_URL, () => HttpResponse.json({ languages }));

/** An organization's languages as the Languages screen and every switch see them, changeable by the handlers below. */
export function languageOrganization(total = 3) {
  type Row = { tag: string; name: string; isDefault: boolean; isBuiltIn: boolean; translated: number | null; canBeRemoved: boolean };
  let rows: Row[] = [
    { tag: 'en', name: 'English', isDefault: true, isBuiltIn: true, translated: null, canBeRemoved: false },
    { tag: 'tr', name: 'Türkçe', isDefault: false, isBuiltIn: true, translated: null, canBeRemoved: true },
  ];
  const recompute = () => (rows = rows.map((r) => ({ ...r, canBeRemoved: !r.isDefault && r.tag !== 'en' })));
  return {
    rows: () => rows,
    add: (tag: string, name: string) => {
      rows = [...rows, { tag, name, isDefault: false, isBuiltIn: false, translated: 0, canBeRemoved: true }];
      recompute();
    },
    makeDefault: (tag: string) => {
      rows = rows.map((r) => ({ ...r, isDefault: r.tag === tag }));
      recompute();
    },
    remove: (tag: string) => (rows = rows.filter((r) => r.tag !== tag)),
    handlers: [
      http.get(LANGUAGES_URL, () => HttpResponse.json({ languages: rows.map(({ tag, name, isDefault, isBuiltIn }) => ({ tag, name, isDefault, isBuiltIn })) })),
      http.get(`${LANGUAGES_URL}/overview`, () => HttpResponse.json({ total, languages: rows })),
    ],
  };
}
