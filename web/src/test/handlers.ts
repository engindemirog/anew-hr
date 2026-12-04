import { http, HttpResponse } from 'msw';
import { SESSION_URL } from '../auth/apiClient';
import { ME_URL, SECOND_FACTOR_URL, SETUP_URL, SIGN_IN_URL, SIGN_OUT_URL } from '../auth/AuthProvider';
import type { CurrentUser } from '../auth/useAuth';
import { ENROLMENT_CONFIRM_URL, ENROLMENT_URL } from '../pages/EnrolPage';
import { SECOND_FACTOR_DISABLE_URL, SECOND_FACTOR_STATUS_URL } from '../pages/SecurityPage';
import { USERS_URL } from '../pages/UsersPage';
import { POSITIONS_URL, type PositionDetails, type PositionStatus } from '../pages/positionBadges';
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

// Spec 0008: positions.
export const sena: CurrentUser = { fullName: 'Sena Specialist', email: 'sena@acme.test', role: 'HrSpecialist', organizationName: 'Acme' };
export const mert: CurrentUser = { fullName: 'Mert Manager', email: 'mert@acme.test', role: 'HrManager', organizationName: 'Acme' };
export const hilal: CurrentUser = { fullName: 'Hilal Hiring', email: 'hilal@acme.test', role: 'HiringManager', organizationName: 'Acme' };

export const HILAL = { id: 'hm-1', fullName: 'Hilal Hiring' };
export const OYA = { id: 'hm-2', fullName: 'Oya Other' };

/** A position as the details answer it; any field can be overridden. */
export function aPosition(overrides: Partial<PositionDetails> = {}): PositionDetails {
  return {
    id: 'p-1',
    businessId: 'POZ-2026-001',
    title: 'Backend Developer',
    unit: 'Engineering',
    hiringManager: HILAL,
    postingText: 'We are hiring.\nJoin us.',
    status: 'Draft',
    createdAt: '2026-12-04T09:00:00Z',
    openedAt: null,
    closedAt: null,
    version: 100,
    ...overrides,
  };
}

/**
 * An organization's positions as the positions API answers them (spec 0008), changeable by the handlers:
 * create numbers from the next id, edit and status changes check the version and bump it. Tests that
 * need a specific refusal put their own handler in front.
 */
export function positionOrganization({ positions = [aPosition()], hiringManagers = [HILAL, OYA] }: { positions?: PositionDetails[]; hiringManagers?: Array<{ id: string; fullName: string }> } = {}) {
  let rows = positions.map((p) => ({ ...p }));
  const requests: Array<{ method: string; path: string; body: unknown }> = [];
  const find = (id: unknown) => rows.find((p) => p.id === id);
  const changed = (row: PositionDetails, next: Partial<PositionDetails>) => {
    rows = rows.map((p) => (p.id === row.id ? { ...p, ...next, version: p.version + 1 } : p));
    return HttpResponse.json({ version: row.version + 1 });
  };
  const STATUS_CHANGES: Record<string, { from: PositionStatus[]; to: PositionStatus }> = {
    open: { from: ['Draft'], to: 'Open' },
    close: { from: ['Draft', 'Open'], to: 'Closed' },
    reopen: { from: ['Closed'], to: 'Open' },
  };
  return {
    rows: () => rows,
    requests,
    handlers: [
      http.get(POSITIONS_URL, () =>
        HttpResponse.json({
          positions: rows.map(({ id, businessId, title, unit, hiringManager, status, createdAt }) => ({ id, businessId, title, unit, hiringManager, status, createdAt })),
        }),
      ),
      http.get(`${POSITIONS_URL}/:id`, ({ params }) => {
        if (params.id === 'hiring-managers') return HttpResponse.json({ hiringManagers });
        const row = find(params.id);
        return row ? HttpResponse.json(row) : problem(404, 'not-found');
      }),
      http.post(POSITIONS_URL, async ({ request }) => {
        const body = (await request.json()) as { title: string; unit: string; hiringManagerId: string | null; postingText: string };
        requests.push({ method: 'POST', path: POSITIONS_URL, body });
        const id = `p-${rows.length + 1}`;
        const businessId = `POZ-2026-${String(rows.length + 1).padStart(3, '0')}`;
        const hiringManager = hiringManagers.find((m) => m.id === body.hiringManagerId) ?? null;
        rows = [
          { id, businessId, title: body.title.trim(), unit: body.unit.trim(), hiringManager, postingText: body.postingText, status: 'Draft', createdAt: '2026-12-04T10:00:00Z', openedAt: null, closedAt: null, version: 1 },
          ...rows,
        ];
        return HttpResponse.json({ id, businessId }, { status: 201 });
      }),
      http.put(`${POSITIONS_URL}/:id`, async ({ params, request }) => {
        const body = (await request.json()) as { title: string; unit: string; hiringManagerId: string | null; postingText: string; version: number };
        requests.push({ method: 'PUT', path: `${POSITIONS_URL}/${String(params.id)}`, body });
        const row = find(params.id);
        if (!row) return problem(404, 'not-found');
        if (row.version !== body.version) return problem(409, 'positions.changed');
        if (row.status !== 'Draft') return problem(409, 'positions.not-draft');
        const hiringManager = hiringManagers.find((m) => m.id === body.hiringManagerId) ?? null;
        return changed(row, { title: body.title.trim(), unit: body.unit.trim(), hiringManager, postingText: body.postingText });
      }),
      http.post(`${POSITIONS_URL}/:id/:change`, async ({ params, request }) => {
        const body = (await request.json()) as { version: number };
        requests.push({ method: 'POST', path: `${POSITIONS_URL}/${String(params.id)}/${String(params.change)}`, body });
        const row = find(params.id);
        const change = STATUS_CHANGES[String(params.change)];
        if (!row || !change) return problem(404, 'not-found');
        if (row.version !== body.version) return problem(409, 'positions.changed');
        if (!change.from.includes(row.status)) return problem(409, 'positions.transition');
        if (params.change === 'open' && row.postingText.trim() === '') return problem(409, 'positions.posting-text-required');
        const at = '2026-12-05T08:00:00Z';
        return changed(row, change.to === 'Closed' ? { status: 'Closed', closedAt: at } : { status: 'Open', openedAt: at, closedAt: null });
      }),
    ],
  };
}
