import { http, HttpResponse } from 'msw';
import { SESSION_URL } from '../auth/apiClient';
import { ME_URL, SECOND_FACTOR_URL, SETUP_URL, SIGN_IN_URL, SIGN_OUT_URL } from '../auth/AuthProvider';
import type { CurrentUser } from '../auth/useAuth';
import { ENROLMENT_CONFIRM_URL, ENROLMENT_URL } from '../pages/EnrolPage';
import { SECOND_FACTOR_DISABLE_URL, SECOND_FACTOR_STATUS_URL } from '../pages/SecurityPage';
import { USERS_URL } from '../pages/UsersPage';
import type { Criterion, CriterionType } from '../pages/criterionBadges';
import { POSITIONS_URL, type PositionDetails, type PositionStatus } from '../pages/positionBadges';
import { CANDIDATES_URL, NEXT_CONSENT, type CandidateDetails, type ConsentStatus, type MaskedApplication } from '../pages/candidateApi';
import {
  APPLICATIONS_URL,
  BULK_MAX,
  moveReasonsFor,
  nextStage,
  previousStage,
  rationaleLength,
  type ApplicationDetails,
  type ArchiveReason,
  type BulkRefusal,
  type MoveReason,
  type PipelineCard,
} from '../pages/pipelineApi';
import { ENGINE_KEY_URL, ENGINE_MODEL_URL, ENGINE_PROVIDER_URL, ENGINE_TEST_URL, type ConnectionTestOutcome, type EngineProviderChoice, type EngineProviderSetup, type EngineProviderView } from '../pages/engineProviderApi';
import { INTEGRATION_KEYS_URL, type IntegrationKey, type IntegrationKeysView } from '../pages/integrationKeysApi';
import { WEBHOOKS_URL, type WebhookDeliveriesView, type WebhookDelivery, type WebhookEndpoint, type WebhookEndpointsView } from '../pages/webhooksApi';
import { LANGUAGES_URL } from '../i18n/LanguagesProvider';
import type { CandidateCv, CvEvidenceText, CvView } from '../pages/cvApi';
import type { CriterionSuggestion, SuggestionRun } from '../pages/criteriaSuggestionApi';
import { BUILT_IN_LANGUAGES, type LanguageInfo } from '../i18n/useLanguages';
import type { Finding, InterviewKitView, KitCriterion, KitQuestion, KitSuggestion, ScorecardView } from '../pages/kitApi';
import { noteLength, VERDICTS, type MatchAssessmentDetails, type MatchAssessmentView, type MatchRow, type Verdict } from '../pages/matchApi';
import type { ComparisonCell, ComparisonColumn, ComparisonCriterion, ComparisonView } from '../pages/comparisonApi';
import type { CandidateSummary, SummaryBlock, SummaryFinding, SummaryInterview } from '../pages/summaryApi';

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
    criteria: [],
    ...overrides,
  };
}

/**
 * An organization's positions as the positions API answers them (spec 0008), changeable by the handlers:
 * create numbers from the next id, edit and status changes check the version and bump it. Tests that
 * need a specific refusal put their own handler in front.
 */
export function positionOrganization({
  positions = [aPosition()],
  hiringManagers = [HILAL, OYA],
  applications = {},
  suggestions = {},
  nextRuns = [],
}: {
  positions?: PositionDetails[];
  hiringManagers?: Array<{ id: string; fullName: string }>;
  applications?: Record<string, MaskedApplication[]>;
  /** Spec 0014: each position's newest engine answer. */
  suggestions?: Record<string, SuggestionRun | null>;
  /** Spec 0014: what the engine answers to the next requests for suggestions, in order. */
  nextRuns?: SuggestionRun[];
} = {}) {
  const runs: Record<string, SuggestionRun | null> = { ...suggestions };
  const answers = [...nextRuns];
  const view = (id: string) => HttpResponse.json({ latest: runs[id] ?? null });
  let rows = positions.map((p) => ({ ...p }));
  const requests: Array<{ method: string; path: string; body: unknown }> = [];
  const find = (id: unknown) => rows.find((p) => p.id === id);
  const changed = (row: PositionDetails, next: Partial<PositionDetails>) => {
    rows = rows.map((p) => (p.id === row.id ? { ...p, ...next, version: p.version + 1 } : p));
    return HttpResponse.json({ version: row.version + 1 });
  };
  let nextCriterion = rows.reduce((most, p) => most + p.criteria.length, 0);
  const criteriaRefusal = (row: PositionDetails, version: number) =>
    row.version !== version ? problem(409, 'positions.changed') : row.status !== 'Draft' ? problem(409, 'positions.not-draft') : undefined;
  const duplicate = (row: PositionDetails, text: string, except?: string) =>
    row.criteria.some((c) => c.id !== except && c.text.toLowerCase() === text.trim().toLowerCase());
  const criteriaChanged = (row: PositionDetails, criteria: Criterion[]) => {
    const next = { ...row, criteria, version: row.version + 1 };
    rows = rows.map((p) => (p.id === row.id ? next : p));
    return HttpResponse.json(next);
  };
  const STATUS_CHANGES: Record<string, { from: PositionStatus[]; to: PositionStatus }> = {
    open: { from: ['Draft'], to: 'Open' },
    close: { from: ['Draft', 'Open'], to: 'Closed' },
    reopen: { from: ['Closed'], to: 'Open' },
  };
  return {
    rows: () => rows,
    requests,
    runs: () => runs,
    handlers: [
      // Spec 0014: the engine's suggestions, under the position; registered before `/:id/:change`.
      http.get(`${POSITIONS_URL}/:id/criteria-suggestions`, ({ params }) => (find(params.id) ? view(String(params.id)) : problem(404, 'not-found'))),
      http.post(`${POSITIONS_URL}/:id/criteria-suggestions`, async ({ params, request }) => {
        requests.push({ method: 'POST', path: `${POSITIONS_URL}/${String(params.id)}/criteria-suggestions`, body: await request.json() });
        const row = find(params.id);
        if (!row) return problem(404, 'not-found');
        if (row.status !== 'Draft') return problem(409, 'positions.not-draft');
        if (row.postingText.trim() === '') return problem(409, 'criteria-suggestions.posting-empty');
        if (row.criteria.length >= 30) return problem(409, 'criteria.limit');
        runs[row.id] = answers.shift() ?? runs[row.id] ?? null;
        return view(row.id);
      }),
      http.post(`${POSITIONS_URL}/:id/criteria-suggestions/:suggestionId/:decision`, async ({ params, request }) => {
        const body = (await request.json()) as { version?: number; text?: string; type?: CriterionType; note?: string };
        requests.push({ method: 'POST', path: `${POSITIONS_URL}/${String(params.id)}/criteria-suggestions/${String(params.suggestionId)}/${String(params.decision)}`, body });
        const row = find(params.id);
        const run = row ? runs[row.id] : undefined;
        const suggestion = run?.pending.find((s) => s.id === params.suggestionId);
        if (!row || !run || !suggestion) return problem(409, 'criteria-suggestions.replaced');
        if (row.status !== 'Draft') return problem(409, 'positions.not-draft');
        const left: SuggestionRun = { ...run, pending: run.pending.filter((s) => s.id !== suggestion.id) };
        if (params.decision === 'dismiss') {
          runs[row.id] = { ...left, dismissed: run.dismissed + 1 };
          return view(row.id);
        }
        if (row.version !== body.version) return problem(409, 'positions.changed');
        if (row.criteria.length >= 30) return problem(409, 'criteria.limit');
        const text = (body.text ?? suggestion.text).trim();
        if (duplicate(row, text)) return problem(409, 'criteria.duplicate');
        const type = body.type ?? suggestion.type;
        const note = (body.note ?? suggestion.note).trim();
        const changedWords = text !== suggestion.text || type !== suggestion.type || note !== suggestion.note;
        runs[row.id] = changedWords ? { ...left, acceptedWithChanges: run.acceptedWithChanges + 1 } : { ...left, accepted: run.accepted + 1 };
        nextCriterion += 1;
        const next = { ...row, criteria: [...row.criteria, { id: `c-${nextCriterion}`, text, type, note, fromSuggestion: true }], version: row.version + 1 };
        rows = rows.map((p) => (p.id === row.id ? next : p));
        return HttpResponse.json({ position: next, suggestions: { latest: runs[row.id] } });
      }),
      http.get(POSITIONS_URL, () =>
        HttpResponse.json({
          positions: rows.map(({ id, businessId, title, unit, hiringManager, status, createdAt }) => ({ id, businessId, title, unit, hiringManager, status, createdAt })),
        }),
      ),
      // Spec 0010: a position's applications, masked, as the server answers them.
      http.get(`${POSITIONS_URL}/:id/applications`, ({ params }) =>
        find(params.id) ? HttpResponse.json({ applications: applications[String(params.id)] ?? [] }) : problem(404, 'not-found'),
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
          { id, businessId, title: body.title.trim(), unit: body.unit.trim(), hiringManager, postingText: body.postingText, status: 'Draft', createdAt: '2026-12-04T10:00:00Z', openedAt: null, closedAt: null, version: 1, criteria: [] },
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
      // Spec 0009: criteria, under the position. Each change checks the version and status, bumps the version
      // and answers the whole details, as the API does. Registered before `/:id/:change`, which would match `/criteria`.
      http.post(`${POSITIONS_URL}/:id/criteria`, async ({ params, request }) => {
        const body = (await request.json()) as { text: string; type: CriterionType; note: string; version: number };
        requests.push({ method: 'POST', path: `${POSITIONS_URL}/${String(params.id)}/criteria`, body });
        const row = find(params.id);
        if (!row) return problem(404, 'not-found');
        const refused = criteriaRefusal(row, body.version);
        if (refused) return refused;
        if (row.criteria.length >= 30) return problem(409, 'criteria.limit');
        if (duplicate(row, body.text)) return problem(409, 'criteria.duplicate');
        nextCriterion += 1;
        const added: Criterion = { id: `c-${nextCriterion}`, text: body.text.trim(), type: body.type, note: body.note.trim() };
        return criteriaChanged(row, [...row.criteria, added]);
      }),
      http.put(`${POSITIONS_URL}/:id/criteria/:criterionId`, async ({ params, request }) => {
        const body = (await request.json()) as { text: string; type: CriterionType; note: string; version: number };
        requests.push({ method: 'PUT', path: `${POSITIONS_URL}/${String(params.id)}/criteria/${String(params.criterionId)}`, body });
        const row = find(params.id);
        const criterion = row?.criteria.find((c) => c.id === params.criterionId);
        if (!row || !criterion) return problem(404, 'not-found');
        const refused = criteriaRefusal(row, body.version);
        if (refused) return refused;
        if (duplicate(row, body.text, criterion.id)) return problem(409, 'criteria.duplicate');
        return criteriaChanged(row, row.criteria.map((c) => (c.id === criterion.id ? { ...c, text: body.text.trim(), type: body.type, note: body.note.trim() } : c)));
      }),
      http.post(`${POSITIONS_URL}/:id/criteria/:criterionId/:action`, async ({ params, request }) => {
        const body = (await request.json()) as { direction?: 'up' | 'down'; version: number };
        requests.push({ method: 'POST', path: `${POSITIONS_URL}/${String(params.id)}/criteria/${String(params.criterionId)}/${String(params.action)}`, body });
        const row = find(params.id);
        const index = row ? row.criteria.findIndex((c) => c.id === params.criterionId) : -1;
        if (!row || index < 0) return problem(404, 'not-found');
        const refused = criteriaRefusal(row, body.version);
        if (refused) return refused;
        if (params.action === 'remove') return criteriaChanged(row, row.criteria.filter((c) => c.id !== params.criterionId));
        const target = body.direction === 'up' ? index - 1 : index + 1;
        if (target < 0 || target >= row.criteria.length) return problem(409, 'criteria.cannot-move');
        const order = [...row.criteria];
        [order[index], order[target]] = [order[target], order[index]];
        return criteriaChanged(row, order);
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

/** Spec 0014: one suggestion of the engine; any field can be overridden. */
export function aSuggestion(overrides: Partial<CriterionSuggestion> = {}): CriterionSuggestion {
  return { id: 's-1', text: '5+ years backend', type: 'Required', note: 'CV, experience section', passage: 'at least five years of backend development', ...overrides };
}

/** Spec 0014: an engine answer; any field can be overridden. */
export function aSuggestionRun(overrides: Partial<SuggestionRun> = {}): SuggestionRun {
  return {
    id: 'r-1',
    model: 'claude-opus-5-5',
    requestedAt: '2026-12-05T14:02:00Z',
    setAsideCount: 0,
    accepted: 0,
    acceptedWithChanges: 0,
    dismissed: 0,
    pending: [
      aSuggestion(),
      aSuggestion({ id: 's-2', text: 'PostgreSQL', type: 'Preferred', note: 'Interview, technical part', passage: 'PostgreSQL is a plus' }),
      aSuggestion({ id: 's-3', text: 'English B2+', type: 'Required', note: 'Reference call', passage: 'fluent English (B2 or above)' }),
    ],
    ...overrides,
  };
}

/** Spec 0009: a criterion as the details answer it; any field can be overridden. */
export function aCriterion(overrides: Partial<Criterion> = {}): Criterion {
  return { id: 'c-1', text: '5+ years of backend experience', type: 'Required', note: 'CV, experience section; reference call', ...overrides };
}

/** Spec 0009: n criteria named "Criterion 1" … "Criterion n", ids c-1 … c-n. */
export const criteriaNamed = (count: number): Criterion[] =>
  Array.from({ length: count }, (_, i) => aCriterion({ id: `c-${i + 1}`, text: `Criterion ${i + 1}`, type: i % 3 === 2 ? 'Preferred' : 'Required', note: `Note ${i + 1}` }));

// Spec 0010: candidates.

/** A candidate as the record answers them; any field can be overridden. */
export function aCandidate(overrides: Partial<CandidateDetails> = {}): CandidateDetails {
  return {
    id: 'cand-1',
    businessId: 'A-0001',
    fullName: 'Ayşe Yılmaz',
    email: 'ayse@example.test',
    phone: '+90 532 123 45 67',
    source: 'Referral',
    consentStatus: 'Given',
    consentDate: '2026-11-20',
    retentionEndsOn: '2027-12-05',
    retentionEnded: false,
    createdAt: '2026-12-04T09:00:00Z',
    version: 7,
    applications: [],
    addedByImport: false,
    ...overrides,
  };
}

/** A masked application as a position's Applications card receives it. */
export function aMaskedApplication(overrides: Partial<MaskedApplication> = {}): MaskedApplication {
  return { id: 'app-1', candidateBusinessId: 'A-0001', stage: 'Screening', masked: true, appliedAt: '2026-12-04T10:00:00Z', ...overrides };
}

/**
 * An organization's candidates as the candidates API answers them (spec 0010), changeable by the handlers:
 * recording numbers from the next id, a consent change checks the version and the allowed change, an add
 * checks the position (from `positions`) is Open and not applied to already. Tests that need another
 * refusal put their own handler in front.
 */
export function candidateOrganization({ candidates = [aCandidate()], positions = [] as PositionDetails[], cvs = {} as Record<string, CvView> } = {}) {
  let rows = candidates.map((c) => ({ ...c, applications: [...c.applications] }));
  const files: Record<string, CvView> = { ...cvs };
  const requests: Array<{ method: string; path: string; body: unknown }> = [];
  const find = (id: unknown) => rows.find((c) => c.id === id);
  const replace = (next: CandidateDetails) => {
    rows = rows.map((c) => (c.id === next.id ? next : c));
    return HttpResponse.json(next);
  };
  return {
    rows: () => rows,
    requests,
    cvs: () => files,
    handlers: [
      ...cvHandlers(files, (id) => find(id), requests),
      http.get(CANDIDATES_URL, () =>
        HttpResponse.json({
          candidates: rows.map(({ id, businessId, fullName, source, consentStatus, retentionEndsOn, retentionEnded }) => ({ id, businessId, fullName, source, consentStatus, retentionEndsOn, retentionEnded })),
        }),
      ),
      http.get(`${CANDIDATES_URL}/:id`, ({ params }) => {
        const row = find(params.id);
        return row ? HttpResponse.json(row) : problem(404, 'not-found');
      }),
      http.post(CANDIDATES_URL, async ({ request }) => {
        const body = (await request.json()) as { fullName: string; email: string | null; phone: string | null; source: CandidateDetails['source']; consentStatus: ConsentStatus; consentDate: string | null; retentionEndsOn: string };
        requests.push({ method: 'POST', path: CANDIDATES_URL, body });
        const id = `cand-${rows.length + 1}`;
        const businessId = `A-${String(rows.length + 1).padStart(4, '0')}`;
        rows = [
          aCandidate({ id, businessId, fullName: body.fullName.trim(), email: body.email?.trim() ?? null, phone: body.phone?.trim() ?? null, source: body.source, consentStatus: body.consentStatus, consentDate: body.consentDate, retentionEndsOn: body.retentionEndsOn, version: 1 }),
          ...rows,
        ];
        return HttpResponse.json({ id, businessId }, { status: 201 });
      }),
      http.post(`${CANDIDATES_URL}/:id/consent`, async ({ params, request }) => {
        const body = (await request.json()) as { status: ConsentStatus; date: string; version: number };
        requests.push({ method: 'POST', path: `${CANDIDATES_URL}/${String(params.id)}/consent`, body });
        const row = find(params.id);
        if (!row) return problem(404, 'not-found');
        if (!body.date) return problem(400, 'validation', { date: ['validation.required'] });
        if (row.version !== body.version) return problem(409, 'candidates.changed');
        if (NEXT_CONSENT[row.consentStatus] !== body.status) return problem(409, 'candidates.consent-transition');
        if (row.consentDate && body.date < row.consentDate) return problem(409, 'candidates.consent-date-order');
        return replace({ ...row, consentStatus: body.status, consentDate: body.date, version: row.version + 1 });
      }),
      http.post(`${CANDIDATES_URL}/:id/applications`, async ({ params, request }) => {
        const body = (await request.json()) as { positionId: string };
        requests.push({ method: 'POST', path: `${CANDIDATES_URL}/${String(params.id)}/applications`, body });
        const row = find(params.id);
        const position = positions.find((p) => p.id === body.positionId);
        if (!row || !position) return problem(404, 'not-found');
        if (position.status !== 'Open') return problem(409, 'applications.position-not-open');
        if (row.applications.some((a) => a.positionId === position.id)) return problem(409, 'applications.already-applied');
        if (row.retentionEnded) return problem(409, 'applications.retention-ended');
        const application = { id: `app-${row.applications.length + 1}`, positionId: position.id, positionBusinessId: position.businessId, positionTitle: position.title, stage: 'Screening' as const, appliedAt: '2026-12-05T09:00:00Z' };
        return replace({ ...row, applications: [application, ...row.applications] });
      }),
    ],
  };
}

// Spec 0015: a candidate's CV.

/** A CV on file as its card receives it; any field can be overridden. */
export function aCv(overrides: Partial<CvView> = {}): CvView {
  return {
    cvId: 'cv-1',
    format: 'Pdf',
    sizeBytes: 250_880,
    pageCount: 2,
    uploadedAt: '2026-12-04T10:00:00Z',
    uploadedByName: 'Sena Specialist',
    textState: 'TextRead',
    ...overrides,
  };
}

/** The masked evidence text of a two-page PDF: markers, line breaks and markup as written. */
export const anEvidenceText = (cvId = 'cv-1'): CvEvidenceText => ({
  cvId,
  format: 'Pdf',
  sections: [
    { number: 1, text: '[name] [name]\nKıdemli Muhasebe Uzmanı\n[e-mail] · [phone]' },
    { number: 2, text: 'Beceriler: SAP FI, <b>IFRS</b>\nDiller: İngilizce (C1)' },
  ],
});

/**
 * The CV endpoints over `files` (candidate id → CV): one CV per candidate, replace and remove only of the CV shown,
 * nothing but removal after the retention end. A new file is a PDF of two pages read, or a DOCX by its name.
 */
function cvHandlers(files: Record<string, CvView>, find: (id: unknown) => CandidateDetails | undefined, requests: Array<{ method: string; path: string; body: unknown }>) {
  let next = Object.keys(files).length + 1;
  const answer = (candidate: CandidateDetails): CandidateCv => {
    const cv = files[candidate.id];
    return { candidateId: candidate.id, retentionEnded: candidate.retentionEnded, cvId: cv?.cvId ?? null, cv: cv && !candidate.retentionEnded ? cv : null };
  };
  const stored = async (request: Request): Promise<CvView> => {
    // Read as text: the test runtime's multipart parser does not take jsdom's File (test/formDataFetch.ts).
    const body = await request.text();
    const name = /name="file"; filename="([^"]*)"/.exec(body)?.[1] ?? '';
    const content = body.slice(body.indexOf('\r\n\r\n') + 4, body.lastIndexOf('\r\n--'));
    const docx = name.endsWith('.docx');
    const file = { size: new TextEncoder().encode(content).length };
    return aCv({ cvId: `cv-${++next}`, format: docx ? 'Docx' : 'Pdf', pageCount: docx ? null : 2, sizeBytes: file.size, uploadedAt: '2026-12-05T09:00:00Z' });
  };
  return [
    http.get(`${CANDIDATES_URL}/:id/cv`, ({ params }) => {
      const candidate = find(params.id);
      return candidate ? HttpResponse.json(answer(candidate)) : problem(404, 'not-found');
    }),
    http.post(`${CANDIDATES_URL}/:id/cv`, async ({ params, request }) => {
      const candidate = find(params.id);
      requests.push({ method: 'POST', path: `${CANDIDATES_URL}/${String(params.id)}/cv`, body: null });
      if (!candidate) return problem(404, 'not-found');
      if (candidate.retentionEnded) return problem(409, 'cvs.retention-ended');
      if (files[candidate.id]) return problem(409, 'cvs.already-exists');
      files[candidate.id] = await stored(request);
      return HttpResponse.json(answer(candidate));
    }),
    http.post(`${CANDIDATES_URL}/:id/cv/:cvId/replace`, async ({ params, request }) => {
      const candidate = find(params.id);
      requests.push({ method: 'POST', path: `${CANDIDATES_URL}/${String(params.id)}/cv/${String(params.cvId)}/replace`, body: null });
      if (!candidate) return problem(404, 'not-found');
      if (candidate.retentionEnded) return problem(409, 'cvs.retention-ended');
      if (files[candidate.id]?.cvId !== params.cvId) return problem(409, 'cvs.changed');
      files[candidate.id] = await stored(request);
      return HttpResponse.json(answer(candidate));
    }),
    http.delete(`${CANDIDATES_URL}/:id/cv/:cvId`, ({ params }) => {
      const candidate = find(params.id);
      requests.push({ method: 'DELETE', path: `${CANDIDATES_URL}/${String(params.id)}/cv/${String(params.cvId)}`, body: null });
      if (!candidate) return problem(404, 'not-found');
      if (files[candidate.id]?.cvId !== params.cvId) return problem(409, 'cvs.changed');
      delete files[candidate.id];
      return HttpResponse.json(answer(candidate));
    }),
    http.get(`${CANDIDATES_URL}/:id/cv/:cvId/evidence-text`, ({ params }) => {
      const candidate = find(params.id);
      const cv = candidate && files[candidate.id];
      if (!candidate || !cv) return problem(404, 'not-found');
      if (cv.cvId !== params.cvId) return problem(409, 'cvs.changed');
      if (candidate.retentionEnded) return problem(409, 'cvs.retention-ended');
      if (cv.textState === 'NoTextFound') return problem(409, 'cvs.no-text');
      return HttpResponse.json(anEvidenceText(cv.cvId));
    }),
    http.get(`${CANDIDATES_URL}/:id/cv/:cvId/original`, ({ params }) => {
      const candidate = find(params.id);
      const cv = candidate && files[candidate.id];
      if (!candidate || !cv) return problem(404, 'not-found');
      if (cv.cvId !== params.cvId) return problem(409, 'cvs.changed');
      const name = `${candidate.businessId}-cv.${cv.format === 'Pdf' ? 'pdf' : 'docx'}`;
      return new HttpResponse('%PDF-1.4 synthetic', {
        headers: { 'Content-Type': 'application/pdf', 'Content-Disposition': `attachment; filename=${name}; filename*=UTF-8''${name}` },
      });
    }),
  ];
}

// Spec 0011: the pipeline and its decisions.

/** An application as its Application screen receives it (masked); any field can be overridden. */
export function anApplication(overrides: Partial<ApplicationDetails> = {}): ApplicationDetails {
  return {
    id: 'app-1',
    candidateBusinessId: 'A-0001',
    positionId: 'p-1',
    positionBusinessId: 'POZ-2026-001',
    positionTitle: 'Backend Developer',
    stage: 'Screening',
    masked: true,
    appliedAt: '2026-12-01T09:00:00Z',
    inStageSince: '2026-12-01T09:00:00Z',
    archived: false,
    archivedAt: null,
    archiveReason: null,
    retentionEnded: false,
    version: 11,
    history: [{ at: '2026-12-01T09:00:00Z', actorName: 'Sena Specialist', action: 'Added', fromStage: null, toStage: 'Screening', archiveReason: null, rationale: null }],
    evidence: 'None',
    evidenceUploadedAt: null,
    ...overrides,
  };
}

/** The card the pipeline shows for an application. */
export const cardOf = ({ id, candidateBusinessId, stage, masked, appliedAt, inStageSince, archived, archivedAt, archiveReason, version, retentionEnded }: ApplicationDetails): PipelineCard => ({
  id,
  candidateBusinessId,
  stage,
  masked,
  appliedAt,
  inStageSince,
  archived,
  archivedAt,
  archiveReason,
  version,
  retentionEnded,
});

/**
 * A position's pipeline and its applications as the pipeline API answers them (spec 0011), changeable by the
 * decisions: each checks the version, the one-step move, the archive state, the retention end and the rationale's
 * bounds as the server does, and appends its history line. Every request is recorded.
 */
export function pipelineOrganization({ positions = [aPosition({ status: 'Open' })], applications = [anApplication()], now = '2026-12-05T10:00:00Z' } = {}) {
  let rows = applications.map((a) => ({ ...a, history: [...a.history] }));
  const requests: Array<{ path: string; body: Record<string, unknown> }> = [];
  const find = (id: unknown) => rows.find((a) => a.id === id);
  const save = (next: ApplicationDetails) => {
    rows = rows.map((a) => (a.id === next.id ? next : a));
    return HttpResponse.json(next);
  };
  const rationaleError = (rationale: unknown) => {
    const text = typeof rationale === 'string' ? rationale.trim() : '';
    if (text === '') return problem(400, 'validation', { rationale: ['validation.required'] });
    if (rationaleLength(text) < 10) return problem(400, 'validation', { rationale: ['applications.rationale-too-short'] });
    if (rationaleLength(text) > 1000) return problem(400, 'validation', { rationale: ['applications.rationale-too-long'] });
    return undefined;
  };
  // Spec 0020: a forward move's note — blank is none; Other needs one; else the rationale's bounds.
  const noteError = (note: unknown, reason: unknown, field: string) => {
    const text = typeof note === 'string' ? note.trim() : '';
    if (text === '') return reason === 'Other' ? problem(400, 'validation', { [field]: ['applications.note-required'] }) : undefined;
    if (rationaleLength(text) < 10) return problem(400, 'validation', { [field]: ['applications.rationale-too-short'] });
    if (rationaleLength(text) > 1000) return problem(400, 'validation', { [field]: ['applications.rationale-too-long'] });
    return undefined;
  };
  const line = (
    action: ApplicationDetails['history'][number]['action'],
    from: ApplicationDetails['stage'] | null,
    to: ApplicationDetails['stage'],
    reason: ArchiveReason | null,
    rationale: string,
    move: { moveReason?: MoveReason; batchSize?: number } = {},
  ) => ({
    at: now,
    actorName: 'Sena Specialist',
    action,
    fromStage: from,
    toStage: to,
    archiveReason: reason,
    rationale: rationale.trim() === '' ? null : rationale.trim(),
    ...(move.moveReason ? { moveReason: move.moveReason, batchSize: move.batchSize ?? null } : {}),
  });
  async function decide(params: Record<string, unknown>, request: Request, path: string) {
    const body = (await request.json()) as Record<string, unknown>;
    requests.push({ path: `${APPLICATIONS_URL}/${String(params.id)}/${path}`, body });
    const row = find(params.id);
    if (!row) return { row: undefined, body, refused: problem(404, 'not-found') };
    // Spec 0020 (plan A-3): a move's version is checked first; a forward move then answers to its reason and note.
    if (path === 'moves' && row.version !== body.version) return { row, body, refused: problem(409, 'applications.changed') };
    const forward = path === 'moves' && !row.archived && body.toStage === nextStage(row.stage);
    if (forward) {
      const reason = typeof body.reason === 'string' ? body.reason : '';
      if (reason === '') return { row, body, refused: problem(400, 'validation', { reason: ['applications.reason-required'] }) };
      if (!moveReasonsFor(body.toStage as ApplicationDetails['stage']).includes(reason as MoveReason)) return { row, body, refused: problem(400, 'validation', { reason: ['applications.reason-not-allowed'] }) };
      return { row, body, refused: noteError(body.rationale, reason, 'rationale') };
    }
    if (path === 'moves' && body.reason != null) return { row, body, refused: problem(400, 'validation', { reason: ['applications.reason-not-allowed'] }) };
    return { row, body, refused: rationaleError(body.rationale) ?? (row.version !== body.version ? problem(409, 'applications.changed') : undefined) };
  }
  return {
    rows: () => rows,
    requests,
    handlers: [
      http.get(`${POSITIONS_URL}/:id/pipeline`, ({ params }) => {
        const position = positions.find((p) => p.id === params.id);
        if (!position) return problem(404, 'not-found');
        return HttpResponse.json({
          positionId: position.id,
          positionBusinessId: position.businessId,
          positionTitle: position.title,
          positionStatus: position.status,
          applications: rows.filter((a) => a.positionId === position.id).map(cardOf),
        });
      }),
      http.get(`${APPLICATIONS_URL}/:id`, ({ params }) => {
        const row = find(params.id);
        return row ? HttpResponse.json(row) : problem(404, 'not-found');
      }),
      // Spec 0018: an empty interview kit, unless a test brings its own kit handlers first.
      http.get(`${APPLICATIONS_URL}/:id/interview-kit`, ({ params }) => {
        const row = find(params.id);
        return row ? HttpResponse.json(emptyKit(row.id, row.candidateBusinessId)) : problem(404, 'not-found');
      }),
      // Spec 0016: an application nobody assessed yet, unless a test brings its own match handlers first.
      http.get(`${APPLICATIONS_URL}/:id/match-assessment`, ({ params }) => {
        const row = find(params.id);
        return row ? HttpResponse.json(notAssessed(row.id, row.candidateBusinessId)) : problem(404, 'not-found');
      }),
      http.post(`${APPLICATIONS_URL}/:id/moves`, async ({ params, request }) => {
        const { row, body, refused } = await decide(params, request, 'moves');
        if (!row || refused) return refused;
        if (row.archived) return problem(409, 'applications.archived');
        if (body.toStage !== nextStage(row.stage) && body.toStage !== previousStage(row.stage)) return problem(409, 'applications.stage-transition');
        if (row.retentionEnded) return problem(409, 'applications.retention-ended');
        const to = body.toStage as ApplicationDetails['stage'];
        const moveReason = to === nextStage(row.stage) ? (body.reason as MoveReason) : undefined;
        return save({ ...row, stage: to, inStageSince: now, version: row.version + 1, history: [...row.history, line('Moved', row.stage, to, null, String(body.rationale ?? ''), { moveReason })] });
      }),
      // Spec 0020: Move several — all or none; a refusal names every application that could not move.
      http.post(`${POSITIONS_URL}/:id/pipeline/moves`, async ({ params, request }) => {
        const body = (await request.json()) as { fromStage: ApplicationDetails['stage']; items: Array<{ applicationId: string; version: number }>; reason: string | null; note: string };
        requests.push({ path: `${POSITIONS_URL}/${String(params.id)}/pipeline/moves`, body: body as unknown as Record<string, unknown> });
        const to = nextStage(body.fromStage);
        if (!to) return problem(400, 'validation', { fromStage: ['applications.stage-invalid'] });
        if (!Array.isArray(body.items) || body.items.length === 0 || body.items.length > BULK_MAX) return problem(400, 'validation', { items: ['applications.bulk-size'] });
        if (!body.reason) return problem(400, 'validation', { reason: ['applications.reason-required'], ...(noteError(body.note, null, 'note') ? { note: ['applications.rationale-too-short'] } : {}) });
        if (!moveReasonsFor(to).includes(body.reason as MoveReason)) return problem(400, 'validation', { reason: ['applications.reason-not-allowed'] });
        const noteRefused = noteError(body.note, body.reason, 'note');
        if (noteRefused) return noteRefused;
        const refused: BulkRefusal[] = [];
        for (const item of body.items) {
          const row = find(item.applicationId);
          const code = !row
            ? 'applications.not-found'
            : row.positionId !== params.id
              ? 'applications.other-position'
              : row.version !== item.version
                ? 'applications.changed'
                : row.archived
                  ? 'applications.archived'
                  : row.stage !== body.fromStage
                    ? 'applications.not-in-stage'
                    : row.retentionEnded
                      ? 'applications.retention-ended'
                      : undefined;
          if (code) refused.push({ applicationId: item.applicationId, businessId: row ? row.candidateBusinessId : null, code });
        }
        if (refused.length > 0) return HttpResponse.json({ status: 409, code: 'applications.bulk-refused', refused }, { status: 409 });
        const ids = new Set(body.items.map((i) => i.applicationId));
        const note = typeof body.note === 'string' ? body.note : '';
        rows = rows.map((a) =>
          ids.has(a.id)
            ? { ...a, stage: to, inStageSince: now, version: a.version + 1, history: [...a.history, line('Moved', a.stage, to, null, note, { moveReason: body.reason as MoveReason, batchSize: ids.size })] }
            : a,
        );
        return HttpResponse.json({ moved: ids.size, stage: to });
      }),
      // Spec 0021: the export — an exact separator name, the position's applications minus those whose retention
      // ended, counts in the headers. Refusals by role come from a test's own handler placed first.
      http.post(`${POSITIONS_URL}/:id/pipeline/export`, async ({ params, request }) => {
        const body = (await request.json()) as { separator?: unknown };
        requests.push({ path: `${POSITIONS_URL}/${String(params.id)}/pipeline/export`, body: body as Record<string, unknown> });
        const position = positions.find((p) => p.id === params.id);
        if (!position) return problem(404, 'not-found');
        if (body.separator !== 'Comma' && body.separator !== 'Semicolon') return problem(400, 'validation', { separator: ['export.separator-invalid'] });
        const mine = rows.filter((a) => a.positionId === position.id);
        const kept = mine.filter((a) => !a.retentionEnded);
        const day = now.slice(0, 10);
        return new HttpResponse(`Position\r\n${kept.map((a) => a.candidateBusinessId).join('\r\n')}`, {
          headers: {
            'Content-Type': 'text/csv; charset=utf-8',
            'Content-Disposition': `attachment; filename=${position.businessId}_${day}.csv; filename*=UTF-8''${position.businessId}_${day}.csv`,
            'X-Export-Rows': String(kept.length),
            'X-Export-Left-Out': String(mine.length - kept.length),
          },
        });
      }),
      http.post(`${APPLICATIONS_URL}/:id/archive`, async ({ params, request }) => {
        const { row, body, refused } = await decide(params, request, 'archive');
        if (!body.reason) return problem(400, 'validation', { reason: ['validation.required'], ...(rationaleError(body.rationale) ? { rationale: ['applications.rationale-too-short'] } : {}) });
        if (!row || refused) return refused;
        if (row.archived) return problem(409, 'applications.archived');
        const reason = body.reason as ArchiveReason;
        return save({ ...row, archived: true, archivedAt: now, archiveReason: reason, version: row.version + 1, history: [...row.history, line('Archived', row.stage, row.stage, reason, String(body.rationale))] });
      }),
      http.post(`${APPLICATIONS_URL}/:id/restore`, async ({ params, request }) => {
        const { row, body, refused } = await decide(params, request, 'restore');
        if (!row || refused) return refused;
        if (!row.archived) return problem(409, 'applications.not-archived');
        if (row.retentionEnded) return problem(409, 'applications.retention-ended');
        return save({ ...row, archived: false, archivedAt: null, archiveReason: null, inStageSince: now, version: row.version + 1, history: [...row.history, line('Restored', row.stage, row.stage, null, String(body.rationale))] });
      }),
      http.get(POSITIONS_URL, () =>
        HttpResponse.json({ positions: positions.map(({ id, businessId, title, unit, hiringManager, status, createdAt }) => ({ id, businessId, title, unit, hiringManager, status, createdAt })) }),
      ),
    ],
  };
}

// Spec 0013: the organization's engine provider, changeable by the handlers below. Test keys are plainly fake.
export const ENGINE_CHOICES: EngineProviderChoice[] = [{ provider: 'Anthropic', models: ['claude-opus-5-5', 'claude-sonnet-5-5'], defaultModel: 'claude-opus-5-5' }];

export function engineOrganization(initial?: Partial<EngineProviderSetup>) {
  let setup: EngineProviderSetup | null = initial
    ? { provider: 'Anthropic', model: 'claude-opus-5-5', keyLastFour: '7Qx2', lastTestOutcome: null, lastTestedAt: null, updatedAt: '2026-12-05T09:00:00Z', version: 700, ...initial }
    : null;
  let outcome: ConnectionTestOutcome = 'Connected';
  const requests: Array<{ method: string; url: string; body: unknown }> = [];
  const view = (): EngineProviderView => ({ configured: setup !== null, setup, choices: ENGINE_CHOICES });
  const lastFour = (key: string) => [...key.trim()].slice(-4).join('');
  const keyError = (key: string) => {
    const trimmed = key.trim();
    if (trimmed.length === 0) return 'validation.required';
    if ([...trimmed].length < 20) return 'engine-provider.key-too-short';
    if ([...trimmed].length > 300) return 'engine-provider.key-too-long';
    return /[^\x21-\x7E]/u.test(trimmed) ?'engine-provider.key-invalid-characters' : undefined;
  };
  const changed = (version: unknown) => !setup || version !== setup.version;
  const bump = (next: Partial<EngineProviderSetup>) => {
    setup = { ...setup!, ...next, version: setup!.version + 1, updatedAt: '2026-12-05T10:00:00Z' };
  };
  return {
    get setup() {
      return setup;
    },
    set outcome(value: ConnectionTestOutcome) {
      outcome = value;
    },
    requests,
    handlers: [
      http.get(ENGINE_PROVIDER_URL, () => HttpResponse.json(view())),
      http.put(ENGINE_PROVIDER_URL, async ({ request }) => {
        const body = (await request.json()) as { provider: string; model: string; apiKey: string };
        requests.push({ method: 'PUT', url: ENGINE_PROVIDER_URL, body });
        const error = keyError(body.apiKey);
        if (error) return problem(400, 'validation', { apiKey: [error] });
        if (setup) return problem(409, 'engine-provider.exists');
        setup = { provider: 'Anthropic', model: body.model, keyLastFour: lastFour(body.apiKey), lastTestOutcome: null, lastTestedAt: null, updatedAt: '2026-12-05T09:30:00Z', version: 701 };
        return HttpResponse.json(view());
      }),
      http.post(ENGINE_MODEL_URL, async ({ request }) => {
        const body = (await request.json()) as { model: string; version: number };
        requests.push({ method: 'POST', url: ENGINE_MODEL_URL, body });
        if (changed(body.version)) return problem(409, 'engine-provider.changed');
        bump({ model: body.model, lastTestOutcome: null, lastTestedAt: null });
        return HttpResponse.json(view());
      }),
      http.post(ENGINE_KEY_URL, async ({ request }) => {
        const body = (await request.json()) as { apiKey: string; version: number };
        requests.push({ method: 'POST', url: ENGINE_KEY_URL, body });
        const error = keyError(body.apiKey);
        if (error) return problem(400, 'validation', { apiKey: [error] });
        if (changed(body.version)) return problem(409, 'engine-provider.changed');
        bump({ keyLastFour: lastFour(body.apiKey), lastTestOutcome: null, lastTestedAt: null });
        return HttpResponse.json(view());
      }),
      http.delete(ENGINE_PROVIDER_URL, ({ request }) => {
        const version = Number(new URL(request.url).searchParams.get('version'));
        requests.push({ method: 'DELETE', url: request.url, body: null });
        if (changed(version)) return problem(409, 'engine-provider.changed');
        setup = null;
        return HttpResponse.json(view());
      }),
      http.post(ENGINE_TEST_URL, async ({ request }) => {
        const body = (await request.json()) as { version: number };
        requests.push({ method: 'POST', url: ENGINE_TEST_URL, body });
        if (!setup) return problem(409, 'engine-provider.not-configured');
        if (changed(body.version)) return problem(409, 'engine-provider.changed');
        bump({ lastTestOutcome: outcome, lastTestedAt: '2026-12-05T11:00:00Z' });
        return HttpResponse.json({ outcome, testedAt: '2026-12-05T11:00:00Z', kept: true });
      }),
    ],
  };
}

// Spec 0016: the match matrix of an application.

/** An application nobody has assessed, with the reason a new assessment cannot be asked now, if any. */
export const notAssessed = (applicationId = 'app-1', candidateBusinessId = 'A-0001', unavailable: MatchAssessmentView['unavailable'] = null): MatchAssessmentView => ({
  applicationId,
  candidateBusinessId,
  unavailable,
  assessment: null,
});

/** A row of Screen 1, met on a page-2 passage by default; any field can be overridden. */
export function aMatchRow(overrides: Partial<MatchRow> = {}): MatchRow {
  return {
    criterionId: 'c-1',
    place: 1,
    criterionText: '5+ years of backend development in C#',
    criterionType: 'Required',
    verdict: 'Met',
    passageNotFound: false,
    explanation: 'Six years of backend work in C# are listed.',
    passages: [{ text: 'Backend developer, C# and .NET (2018 – 2024)', page: 2 }],
    humanVerdict: null,
    ...overrides,
  };
}

/** The usual rows: met, uncertain (no passage found), not met. */
export const MATCH_ROWS: MatchRow[] = [
  aMatchRow(),
  aMatchRow({ criterionId: 'c-2', place: 2, criterionText: 'Kubernetes in production', verdict: 'Uncertain', passageNotFound: true, explanation: 'A container platform is named without a project.', passages: [] }),
  aMatchRow({ criterionId: 'c-3', place: 3, criterionText: 'React experience', criterionType: 'Preferred', verdict: 'NotMet', explanation: 'Only server-side work is listed.', passages: [{ text: 'Front end: none', page: 1 }] }),
];

const summaryOf = (rows: MatchRow[]) => {
  const shown = rows.map((r) => r.humanVerdict?.verdict ?? r.verdict);
  return { met: shown.filter((v) => v === 'Met').length, total: rows.length, uncertain: shown.filter((v) => v === 'Uncertain').length, byPerson: rows.filter((r) => r.humanVerdict).length };
};

/** An assessment as the card receives it; the summary follows the rows unless given. */
export function anAssessment(overrides: Partial<MatchAssessmentDetails> = {}): MatchAssessmentDetails {
  const rows = overrides.rows ?? MATCH_ROWS;
  return {
    id: 'ma-1',
    model: 'claude-opus-5-5',
    engineVersion: '1.4.0/match-1',
    earlierEngineVersion: false,
    assessedAt: '2026-12-05T09:30:00Z',
    assessedBy: 'Sena Specialist',
    evidence: 'Present',
    summary: summaryOf(rows),
    rows,
    ...overrides,
  };
}

export const assessedView = (assessment: MatchAssessmentDetails = anAssessment(), unavailable: MatchAssessmentView['unavailable'] = null): MatchAssessmentView => ({
  ...notAssessed('app-1', 'A-0001', unavailable),
  assessment,
});

/**
 * The match API of one application (spec 0016): the read answers the current view; each assessment request takes the
 * next scripted answer (a view to show, or a response such as a refusal), else assesses with {@link anAssessment}; a
 * human verdict is checked as the server checks it (verdict, note 10–1000 characters, newest assessment) and recorded
 * on its row. Every request is recorded.
 */
export function matchOrganization({ view = notAssessed(), script = [] as Array<MatchAssessmentView | Response | (() => Promise<Response>)> } = {}) {
  let current = view;
  const requests: Array<{ method: string; url: string; body: unknown }> = [];
  return {
    get view() {
      return current;
    },
    script,
    requests,
    handlers: [
      http.get(`${APPLICATIONS_URL}/:id/match-assessment`, ({ request }) => {
        requests.push({ method: 'GET', url: new URL(request.url).pathname, body: null });
        return HttpResponse.json(current);
      }),
      http.post(`${APPLICATIONS_URL}/:id/match-assessments`, async ({ request }) => {
        requests.push({ method: 'POST', url: new URL(request.url).pathname, body: await request.json() });
        const next = script.shift() ?? assessedView(anAssessment({ id: `ma-${requests.length}` }));
        if (typeof next === 'function') return next();
        if (next instanceof Response) return next;
        current = next;
        return HttpResponse.json(current);
      }),
      http.post('/api/v1/match-assessments/:assessmentId/criteria/:criterionId/human-verdicts', async ({ params, request }) => {
        const body = (await request.json()) as { verdict: unknown; note: unknown };
        requests.push({ method: 'POST', url: new URL(request.url).pathname, body });
        const errors: Record<string, string[]> = {};
        if (!VERDICTS.includes(body.verdict as Verdict)) errors.verdict = ['match.verdict-required'];
        const length = typeof body.note === 'string' ? noteLength(body.note) : 0;
        if (length < 10 || length > 1000) errors.note = ['match.note-length'];
        if (Object.keys(errors).length > 0) return problem(400, 'validation', errors);
        const assessment = current.assessment;
        if (!assessment || assessment.id !== params.assessmentId || assessment.evidence !== 'Present') return problem(409, 'match.changed');
        const rows = assessment.rows.map((row) =>
          row.criterionId === params.criterionId
            ? { ...row, humanVerdict: { verdict: body.verdict as Verdict, note: String(body.note).trim(), actorName: 'Mert Manager', at: '2026-12-05T10:00:00Z' } }
            : row,
        );
        current = { ...current, assessment: { ...assessment, rows, summary: summaryOf(rows) } };
        return HttpResponse.json(current);
      }),
    ],
  };
}

/** A 503 engine-unavailable answer with its reason (spec 0014). */
export const engineUnavailable = (reason: string) =>
  HttpResponse.json({ status: 503, title: 'engine-unavailable', code: 'engine-unavailable', reason }, { status: 503 });

// Spec 0018: the interview kit and scorecards of an application.

/** An interview kit with no question, no suggestion and no scorecard; HR may not ask yet (no assessment). */
export const emptyKit = (applicationId = 'app-1', candidateBusinessId = 'A-0001'): InterviewKitView => ({
  applicationId,
  candidateBusinessId,
  archived: false,
  retentionEnded: false,
  suggest: { unavailable: 'NoAssessment', uncertain: 0 },
  run: null,
  criteria: [],
  kitCount: 0,
  scorecards: [],
  myScorecardId: null,
});

/** A kit question; any field can be overridden. */
export const aKitQuestion = (overrides: Partial<KitQuestion> = {}): KitQuestion => ({
  id: 'q-1',
  question: 'Which clusters did you run in production, and how large were they?',
  listenFor: 'Names the cluster size, the upgrades and an incident.',
  origin: 'EngineAccepted',
  addedBy: 'Sena Specialist',
  addedAt: '2026-12-05T09:40:00Z',
  ...overrides,
});

/** An engine suggestion; any field can be overridden. */
export const aKitSuggestion = (overrides: Partial<KitSuggestion> = {}): KitSuggestion => ({
  id: 's-1',
  question: 'How did you roll out a change to a production cluster?',
  listenFor: 'Describes the rollout steps and how they checked it.',
  ...overrides,
});

/** The criteria of the usual match rows (Required met, Required uncertain, Preferred not met), none with a question. */
export const KIT_CRITERIA: KitCriterion[] = [
  { criterionId: 'c-1', place: 1, text: '5+ years of backend development in C#', type: 'Required', verdict: 'Met', questions: [], suggestions: [] },
  { criterionId: 'c-2', place: 2, text: 'Kubernetes in production', type: 'Required', verdict: 'Uncertain', questions: [], suggestions: [] },
  { criterionId: 'c-3', place: 3, text: 'React experience', type: 'Preferred', verdict: 'NotMet', questions: [], suggestions: [] },
];

/** HR's kit of the usual criteria: questions and suggestions on criterion c-2 as given, one uncertain criterion. */
export function aKit({ questions = [] as KitQuestion[], suggestions = [] as KitSuggestion[], overrides = {} as Partial<InterviewKitView> } = {}): InterviewKitView {
  const criteria = KIT_CRITERIA.map((c) => (c.criterionId === 'c-2' ? { ...c, questions, suggestions } : c));
  return {
    ...emptyKit(),
    suggest: { unavailable: null, uncertain: 1 },
    run:
      suggestions.length > 0
        ? { id: 'run-1', model: 'claude-opus-5-5', suggestedAt: '2026-12-05T09:35:00Z', suggestedBy: 'Sena Specialist', kept: suggestions.length, setAsideByRules: 0, setAsideProtected: 0, undecided: suggestions.length, fromEarlierAssessment: false }
        : null,
    criteria,
    kitCount: criteria.reduce((sum, c) => sum + c.questions.length, 0),
    ...overrides,
  };
}

// Spec 0017: the comparison of a position's applications.

/** The rows of a comparison, as the position holds them now (Must-have first): the criteria of {@link MATCH_ROWS}. */
export const COMPARISON_CRITERIA: ComparisonCriterion[] = MATCH_ROWS.map((row) => ({ id: row.criterionId, text: row.criterionText, type: row.criterionType }));

/** The cells of a card's rows: a person's newest verdict over the engine's shown one, the row itself as evidence. */
export const cellsOf = (rows: MatchRow[]): ComparisonCell[] =>
  rows.map((row) => ({ criterionId: row.criterionId, verdict: row.humanVerdict?.verdict ?? row.verdict, byPerson: row.humanVerdict !== null, evidence: row }));

/** An assessed column of an application (its masked card), with the usual rows; any field can be overridden. */
export function aColumn(application: ApplicationDetails, overrides: Partial<ComparisonColumn> = {}): ComparisonColumn {
  return {
    applicationId: application.id,
    candidateBusinessId: application.candidateBusinessId,
    stage: application.stage,
    archived: application.archived,
    state: 'Assessed',
    earlierEngineVersion: false,
    summary: summaryOf(MATCH_ROWS),
    cells: cellsOf(MATCH_ROWS),
    ...overrides,
  };
}

/** The kit as a Hiring Manager reads it: no suggest state, no run, no suggestion. */
export const asHiringManager = (view: InterviewKitView): InterviewKitView => ({
  ...view,
  suggest: null,
  run: null,
  criteria: view.criteria.map((c) => ({ ...c, suggestions: [] })),
});

/** Line feed, carriage return, next line, line separator, paragraph separator (as the server counts them). */
const LINE_BREAKS = [0x0a, 0x0d, 0x85, 0x2028, 0x2029];

const textError = (text: unknown, min: number, max: number, optional: boolean): string | undefined => {
  if (optional && (typeof text !== 'string' || text.trim() === '')) return undefined;
  if (typeof text !== 'string') return 'length';
  if ([...text].some((c) => LINE_BREAKS.includes(c.codePointAt(0)!))) return 'line-break';
  const length = rationaleLength(text);
  return length < min || length > max ? 'length' : undefined;
};

/**
 * The kit API of one application (spec 0018): the read answers the current kit; each question request takes the next
 * scripted answer (a kit to show, or a response such as a refusal), else adds one suggestion to c-2; decisions, added
 * and removed questions and scorecards are checked as the server checks them (lengths, line breaks, 40 questions, a
 * decided or replaced suggestion, the interview date, notes) and change the kit. Every request is recorded.
 */
export function kitOrganization({
  view = aKit(),
  script = [] as Array<InterviewKitView | Response | (() => Promise<Response>)>,
  scorecards = {} as Record<string, ScorecardView>,
  today = '2026-12-05',
} = {}) {
  let current = view;
  const stored = { ...scorecards };
  const requests: Array<{ method: string; url: string; body: unknown }> = [];
  const record = async (request: Request) => {
    const body = request.method === 'GET' ? null : await request.json();
    requests.push({ method: request.method, url: new URL(request.url).pathname, body });
    return body as Record<string, unknown>;
  };
  const set = (next: InterviewKitView) => {
    current = { ...next, kitCount: next.criteria.reduce((sum, c) => sum + c.questions.length, 0) };
    return HttpResponse.json(current);
  };
  const ownerOf = (suggestionId: string) => current.criteria.find((c) => c.suggestions.some((s) => s.id === suggestionId));
  const undecided = (criteria: KitCriterion[]) => criteria.reduce((sum, c) => sum + c.suggestions.length, 0);
  const decide = (suggestionId: string, question?: KitQuestion) =>
    set({
      ...current,
      criteria: current.criteria.map((c) => ({
        ...c,
        suggestions: c.suggestions.filter((s) => s.id !== suggestionId),
        questions: question && c.suggestions.some((s) => s.id === suggestionId) ? [...c.questions, question] : c.questions,
      })),
      run: current.run ? { ...current.run, undecided: current.run.undecided - 1 } : null,
    });
  const textErrors = (body: Record<string, unknown>, listenOptional: boolean) => {
    const errors: Record<string, string[]> = {};
    const question = textError(body.question, 10, 500, false);
    if (question) errors.question = [question === 'line-break' ? 'kit.line-break' : 'kit.question-length'];
    const listen = textError(body.listenFor, 10, 300, listenOptional);
    if (listen) errors.listenFor = [listen === 'line-break' ? 'kit.line-break' : 'kit.listen-for-length'];
    return errors;
  };
  let added = 0;
  return {
    get view() {
      return current;
    },
    script,
    requests,
    stored,
    handlers: [
      http.get(`${APPLICATIONS_URL}/:id/interview-kit`, async ({ request }) => {
        await record(request);
        return HttpResponse.json(current);
      }),
      http.post(`${APPLICATIONS_URL}/:id/interview-question-runs`, async ({ request }) => {
        await record(request);
        const next = script.shift();
        if (typeof next === 'function') return next();
        if (next instanceof Response) return next;
        if (next) return set(next);
        const fresh = aKitSuggestion({ id: `s-run-${requests.length}`, question: `How did you size the production cluster, round ${requests.length}?` });
        const criteria = current.criteria.map((c) => (c.criterionId === 'c-2' ? { ...c, suggestions: [fresh] } : { ...c, suggestions: [] }));
        return set({
          ...current,
          criteria,
          run: { id: `run-${requests.length}`, model: 'claude-opus-5-5', suggestedAt: '2026-12-05T10:00:00Z', suggestedBy: 'Sena Specialist', kept: 1, setAsideByRules: 0, setAsideProtected: 0, undecided: undecided(criteria), fromEarlierAssessment: false },
        });
      }),
      http.post('/api/v1/interview-question-suggestions/:sid/accept', async ({ params, request }) => {
        const body = await record(request);
        const edited = body.question !== undefined || body.listenFor !== undefined;
        if (edited) {
          const errors = textErrors(body, false);
          if (Object.keys(errors).length > 0) return problem(400, 'validation', errors);
        }
        const owner = ownerOf(String(params.sid));
        if (!owner) return problem(409, 'kit.replaced');
        if (current.kitCount >= 40) return problem(409, 'kit.full');
        const suggestion = owner.suggestions.find((s) => s.id === params.sid)!;
        return decide(
          suggestion.id,
          aKitQuestion({
            id: `q-from-${suggestion.id}`,
            question: edited ? String(body.question).trim() : suggestion.question,
            listenFor: edited ? String(body.listenFor).trim() : suggestion.listenFor,
            origin: edited ? 'EngineEdited' : 'EngineAccepted',
          }),
        );
      }),
      http.post('/api/v1/interview-question-suggestions/:sid/dismiss', async ({ params, request }) => {
        await record(request);
        if (!ownerOf(String(params.sid))) return problem(409, 'kit.replaced');
        return decide(String(params.sid));
      }),
      http.post(`${APPLICATIONS_URL}/:id/interview-kit/questions`, async ({ request }) => {
        const body = await record(request);
        const errors = textErrors(body, true);
        if (typeof body.criterionId !== 'string' || body.criterionId === '') errors.criterionId = ['kit.criterion-required'];
        if (Object.keys(errors).length > 0) return problem(400, 'validation', errors);
        if (current.kitCount >= 40) return problem(409, 'kit.full');
        if (!current.criteria.some((c) => c.criterionId === body.criterionId)) return problem(409, 'kit.changed');
        const listenFor = typeof body.listenFor === 'string' && body.listenFor.trim() !== '' ? body.listenFor.trim() : null;
        const question = aKitQuestion({ id: `q-added-${++added}`, question: String(body.question).trim(), listenFor, origin: 'Human', addedBy: 'Sena Specialist' });
        return set({ ...current, criteria: current.criteria.map((c) => (c.criterionId === body.criterionId ? { ...c, questions: [...c.questions, question] } : c)) });
      }),
      http.post('/api/v1/interview-kit/questions/:qid/removal', async ({ params, request }) => {
        await record(request);
        if (!current.criteria.some((c) => c.questions.some((q) => q.id === params.qid))) return problem(409, 'kit.changed');
        return set({ ...current, criteria: current.criteria.map((c) => ({ ...c, questions: c.questions.filter((q) => q.id !== params.qid) })) });
      }),
      http.post(`${APPLICATIONS_URL}/:id/scorecards`, async ({ request }) => {
        const body = await record(request);
        const errors: Record<string, string[]> = {};
        const date = String(body.interviewDate ?? '');
        const days = (Date.parse(`${today}T00:00:00Z`) - Date.parse(`${date}T00:00:00Z`)) / 86_400_000;
        if (!/^\d{4}-\d{2}-\d{2}$/.test(date) || Number.isNaN(days) || days < 0 || days > 90) errors.interviewDate = ['scorecard.date'];
        const findings = (body.findings ?? []) as Array<{ criterionId: string; finding: Finding | null; note: string }>;
        findings.forEach((f, index) => {
          if (!f.finding) errors[`findings[${index}].Finding`] = ['scorecard.finding-required'];
          const note = typeof f.note === 'string' ? f.note : '';
          const length = rationaleLength(note);
          const needs = f.finding === 'Met' || f.finding === 'NotMet';
          if (needs && note.trim() === '') errors[`findings[${index}].Note`] = ['scorecard.note-required'];
          else if (length > 1000 || (needs && length < 10)) errors[`findings[${index}].Note`] = ['scorecard.note-length'];
        });
        if (Object.keys(errors).length > 0) return problem(400, 'validation', errors);
        if (current.archived) return problem(409, 'kit.archived');
        if ((body.replaces ?? null) !== current.myScorecardId) return problem(409, 'kit.changed');
        const id = `sc-${Object.keys(stored).length + 1}`;
        const count = (kind: Finding) => findings.filter((f) => f.finding === kind).length;
        stored[id] = {
          id,
          applicationId: current.applicationId,
          candidateBusinessId: current.candidateBusinessId,
          author: 'Sena Specialist',
          mine: true,
          interviewDate: date,
          submittedAt: '2026-12-05T10:00:00Z',
          blocks: findings.map((f) => {
            const criterion = current.criteria.find((c) => c.criterionId === f.criterionId)!;
            return { criterionId: f.criterionId, place: criterion.place, criterionText: criterion.text, criterionType: criterion.type, finding: f.finding!, note: f.note.trim() || null };
          }),
        };
        const summary = { id, author: 'Sena Specialist', mine: true, interviewDate: date, submittedAt: '2026-12-05T10:00:00Z', met: count('Met'), notMet: count('NotMet'), stillUnclear: count('StillUnclear'), notCovered: count('NotCovered') };
        return set({ ...current, scorecards: [...current.scorecards.filter((s) => s.id !== current.myScorecardId), summary], myScorecardId: id });
      }),
      http.get('/api/v1/scorecards/:sid', async ({ params, request }) => {
        await record(request);
        const card = stored[String(params.sid)];
        return card ? HttpResponse.json(card) : problem(404, 'not-found');
      }),
    ],
  };
}

/**
 * The comparison API (spec 0017) over the pipeline's applications: refuses a count outside 2–4 or a repeat (400), answers
 * not found for an id that is not an application of the position (404), else the columns in the order the applications
 * were added, each as {@link aColumn} with its overrides. Every request's ids are recorded.
 */
export function comparisonOrganization({
  applications = [] as ApplicationDetails[],
  columns = {} as Record<string, Partial<ComparisonColumn>>,
  criteria = COMPARISON_CRITERIA,
  respond = undefined as ((ids: string[]) => Response | undefined) | undefined,
} = {}) {
  const requests: string[][] = [];
  return {
    requests,
    handlers: [
      http.get(`${POSITIONS_URL}/:id/comparison`, ({ params, request }) => {
        const ids = new URL(request.url).searchParams.getAll('applications');
        requests.push(ids);
        const given = respond?.(ids);
        if (given) return given;
        if (ids.length < 2 || ids.length > 4) return problem(400, 'validation', { applicationIds: ['comparison.count'] });
        if (new Set(ids).size !== ids.length) return problem(400, 'validation', { applicationIds: ['comparison.duplicate'] });
        const found = applications.filter((a) => a.positionId === params.id && ids.includes(a.id));
        if (found.length !== ids.length) return problem(404, 'not-found');
        const ordered = [...found].sort((a, b) => Date.parse(a.appliedAt) - Date.parse(b.appliedAt) || a.candidateBusinessId.localeCompare(b.candidateBusinessId));
        const view: ComparisonView = {
          positionId: String(params.id),
          positionBusinessId: 'POZ-2026-001',
          positionTitle: 'Backend Developer',
          criteria,
          columns: ordered.map((a) => aColumn(a, columns[a.id])),
        };
        return HttpResponse.json(view);
      }),
    ],
  };
}

// Spec 0019: the candidate summary of an application.

/** Hilal's and Sena's findings; any field can be overridden. */
export const aFinding = (overrides: Partial<SummaryFinding> = {}): SummaryFinding => ({
  scorecardId: 'sc-hilal',
  interviewer: 'Hilal Hiring',
  interviewDate: '2026-12-04',
  finding: 'NotMet',
  note: 'Could not name a production service they owned.',
  beforeAssessment: false,
  ...overrides,
});

/**
 * The usual blocks over {@link MATCH_ROWS}: C# met by the engine with Hilal's Not met (findings differ); Kubernetes uncertain
 * with a kit question and only Still unclear / Not covered findings (still open); React not met by the engine, met by a
 * person, no finding (neither).
 */
export const SUMMARY_BLOCKS: SummaryBlock[] = [
  {
    criterionId: 'c-1',
    text: MATCH_ROWS[0].criterionText,
    type: 'Required',
    evidence: cellsOf([MATCH_ROWS[0]])[0],
    stillOpen: false,
    findingsDiffer: true,
    questions: [],
    findings: [aFinding(), aFinding({ scorecardId: 'sc-sena', interviewer: 'Sena Specialist', interviewDate: '2026-12-03', finding: 'Met', note: 'Named two services and their daily load.' })],
  },
  {
    criterionId: 'c-2',
    text: MATCH_ROWS[1].criterionText,
    type: 'Required',
    evidence: cellsOf([MATCH_ROWS[1]])[0],
    stillOpen: true,
    findingsDiffer: false,
    questions: [{ id: 'q-1', question: 'Which clusters did you run in production, and how large were they?', listenFor: 'Names the cluster size, the upgrades and an incident.' }],
    findings: [aFinding({ finding: 'StillUnclear', note: null }), aFinding({ scorecardId: 'sc-sena', interviewer: 'Sena Specialist', interviewDate: '2026-12-03', finding: 'NotCovered', note: null })],
  },
  {
    criterionId: 'c-3',
    text: MATCH_ROWS[2].criterionText,
    type: 'Preferred',
    evidence: cellsOf([{ ...MATCH_ROWS[2], humanVerdict: { verdict: 'Met', note: 'Built the team’s admin screens in React.', actorName: 'Mert Manager', at: '2026-12-05T09:45:00Z' } }])[0],
    stillOpen: false,
    findingsDiffer: false,
    questions: [],
    findings: [],
  },
];

export const SUMMARY_INTERVIEWS: SummaryInterview[] = [
  { scorecardId: 'sc-hilal', interviewer: 'Hilal Hiring', interviewDate: '2026-12-04', submittedAt: '2026-12-04T15:00:00Z', met: 0, notMet: 1, stillUnclear: 1, notCovered: 1, beforeAssessment: false },
  { scorecardId: 'sc-sena', interviewer: 'Sena Specialist', interviewDate: '2026-12-03', submittedAt: '2026-12-03T15:00:00Z', met: 1, notMet: 0, stillUnclear: 0, notCovered: 2, beforeAssessment: false },
];

/** The usual summary of app-1 (A-0001): assessed, two interviews, one criterion still open, one with differing findings. */
export function aSummary(overrides: Partial<CandidateSummary> = {}): CandidateSummary {
  return {
    applicationId: 'app-1',
    candidateBusinessId: 'A-0001',
    stage: 'Interview',
    archived: false,
    positionId: 'p-1',
    positionBusinessId: 'POZ-2026-001',
    positionTitle: 'Backend Developer',
    positionStatus: 'Open',
    preparedAt: '2026-12-05T10:00:00Z',
    state: 'Shown',
    glance: { evidence: 'Assessed', earlierEngineVersion: false, assessment: { met: 2, total: 3, uncertain: 1, byPerson: 1 }, interviews: 2, latestInterview: '2026-12-04' },
    stillOpen: ['c-2'],
    findingsDiffer: ['c-1'],
    blocks: SUMMARY_BLOCKS,
    interviews: SUMMARY_INTERVIEWS,
    ...overrides,
  };
}

/** The summary API (spec 0019): each application's summary as given, or a response (a refusal); unknown ids are not found. */
export function summaryOrganization({ summaries = { 'app-1': aSummary() } as Record<string, CandidateSummary | Response | (() => Response)> } = {}) {
  const requests: string[] = [];
  return {
    requests,
    handlers: [
      http.get(`${APPLICATIONS_URL}/:id/candidate-summary`, ({ params }) => {
        requests.push(String(params.id));
        const given = summaries[String(params.id)];
        if (!given) return problem(404, 'not-found');
        if (typeof given === 'function') return given();
        return given instanceof Response ? given : HttpResponse.json(given);
      }),
    ],
  };
}

// Spec 0023: the organization's integration keys, changeable by the handlers below. Key texts are plainly fake.
export const FAKE_KEY = 'anhr_TESTKEY0FAKE_not-a-real-key-only-a-test-fixture-0000000000'; // gitleaks:allow fake integration key fixture, not a credential

export function anIntegrationKey(overrides: Partial<IntegrationKey> = {}): IntegrationKey {
  return {
    id: 'key-1',
    name: 'Reporting warehouse',
    publicId: 'TESTKEY0AAAA',
    permissions: ['ReadPositions', 'ReadApplications'],
    createdAt: '2026-12-01T09:00:00Z',
    createdByName: 'Ada Admin',
    expiresAt: '2027-03-01T09:00:00Z',
    status: 'Active',
    revokedAt: null,
    revokedByName: null,
    lastUsedAt: null,
    ...overrides,
  };
}

/**
 * The keys and the create / revoke rules as the server applies them: the field codes, a wrong code (`000000`), a locked
 * sign-in (`999999`), an active name taken, the cap of ten. `respond` overrides the next answer of a request kind.
 */
export function integrationKeysOrganization(initial: IntegrationKey[] = [], maxActive = 10) {
  let keys = [...initial];
  let created = 0;
  const requests: Array<{ method: string; url: string; body: unknown }> = [];
  const next: Partial<Record<'list' | 'create' | 'revoke', () => Response | Promise<Response>>> = {};
  const ordered = () => [...keys].sort((a, b) => Number(b.status === 'Active') - Number(a.status === 'Active') || b.createdAt.localeCompare(a.createdAt));
  const view = (): IntegrationKeysView => ({ keys: ordered(), maxActive });
  const take = (kind: 'list' | 'create' | 'revoke') => {
    const answer = next[kind];
    delete next[kind];
    return answer?.();
  };
  return {
    get keys() {
      return keys;
    },
    respond(kind: 'list' | 'create' | 'revoke', answer: () => Response | Promise<Response>) {
      next[kind] = answer;
    },
    requests,
    handlers: [
      http.get(INTEGRATION_KEYS_URL, () => take('list') ?? HttpResponse.json(view())),
      http.post(INTEGRATION_KEYS_URL, async ({ request }) => {
        const body = (await request.json()) as { name: string; permissions: string[]; expiresInDays: number; code: string };
        requests.push({ method: 'POST', url: INTEGRATION_KEYS_URL, body });
        const override = take('create');
        if (override) return override;
        const name = body.name.trim();
        const errors: Record<string, string[]> = {};
        if (name.length === 0) errors.name = ['validation.required'];
        else if ([...name].length > 100) errors.name = ['validation.too-long'];
        else if (/[\n\r]|\p{Zl}|\p{Zp}/u.test(name)) errors.name = ['integration-keys.name-line-break'];
        if (body.permissions.length === 0) errors.permissions = ['integration-keys.permission-required'];
        if (body.code.length === 0) errors.code = ['validation.required'];
        if (Object.keys(errors).length > 0) return problem(400, 'validation', errors);
        const active = keys.filter((key) => key.status === 'Active');
        if (active.length >= maxActive) return problem(409, 'integration-keys.limit');
        if (active.some((key) => key.name.toLowerCase() === name.toLowerCase())) return problem(409, 'integration-keys.name-taken');
        if (body.code === '000000') return problem(401, 'auth.invalid-code');
        if (body.code === '999999') return problem(423, 'auth.locked');
        created += 1;
        const key = anIntegrationKey({
          id: `new-${created}`,
          name,
          publicId: `TESTKEYNEW${String(created).padStart(2, '0')}`,
          permissions: body.permissions as IntegrationKey['permissions'],
          createdAt: `2026-12-07T10:0${created}:00Z`,
        });
        keys = [...keys, key];
        return HttpResponse.json({ id: key.id, key: FAKE_KEY });
      }),
      http.post(`${INTEGRATION_KEYS_URL}/:id/revoke`, ({ params }) => {
        requests.push({ method: 'POST', url: `${INTEGRATION_KEYS_URL}/${String(params.id)}/revoke`, body: null });
        const override = take('revoke');
        if (override) return override;
        const key = keys.find((k) => k.id === params.id);
        if (!key) return problem(404, 'not-found');
        if (key.status === 'Revoked') return problem(409, 'integration-keys.already-revoked');
        keys = keys.map((k) => (k.id === key.id ? { ...k, status: 'Revoked', revokedAt: '2026-12-07T11:00:00Z', revokedByName: 'Ada Admin' } : k));
        return HttpResponse.json({ id: key.id, revokedAt: '2026-12-07T11:00:00Z' });
      }),
    ],
  };
}

// Spec 0024: the organization's webhook endpoints and delivery logs, changeable by the handlers below. Secrets are plainly fake.
export const FAKE_WEBHOOK_SECRET = 'anhr_whsec_not-a-real-secret-only-a-test-fixture-000000000'; // gitleaks:allow fake webhook secret fixture, not a credential

export function aWebhookEndpoint(overrides: Partial<WebhookEndpoint> = {}): WebhookEndpoint {
  return {
    id: 'hook-1',
    name: 'Reporting warehouse',
    address: 'https://hooks.example.test/in?…',
    events: ['ApplicationCreated', 'ApplicationStageChanged'],
    createdAt: '2026-12-01T09:00:00Z',
    createdByName: 'Ada Admin',
    status: 'Active',
    statusChangedAt: null,
    statusChangedByName: null,
    lastDeliveryAt: null,
    lastDeliveryStatus: null,
    ...overrides,
  };
}

export function aWebhookDelivery(overrides: Partial<WebhookDelivery> = {}): WebhookDelivery {
  return {
    id: 'delivery-1',
    eventId: '0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b',
    eventType: 'ApplicationCreated',
    occurredAt: '2026-12-07T09:00:00Z',
    status: 'Delivered',
    attempts: 1,
    lastOutcome: 'Delivered',
    lastStatusCode: 204,
    lastAttemptAt: '2026-12-07T09:00:05Z',
    nextAttemptAt: null,
    ...overrides,
  };
}

type WebhookRequestKind = 'list' | 'register' | 'disable' | 'enable' | 'delete' | 'deliveries';

/**
 * The endpoints and the register / disable / enable / delete rules as the server applies them: the field codes, an
 * address on `10.` refused, a host `nowhere.example.test` not found, a wrong code (`000000`), a locked sign-in
 * (`999999`), a name taken, the cap of five. `respond` overrides the next answer of a request kind.
 */
export function webhooksOrganization(initial: WebhookEndpoint[] = [], deliveries: Record<string, WebhookDelivery[]> = {}, maxEndpoints = 5) {
  let endpoints = [...initial];
  let registered = 0;
  const requests: Array<{ method: string; url: string; body: unknown }> = [];
  const next: Partial<Record<WebhookRequestKind, () => Response | Promise<Response>>> = {};
  const ordered = () =>
    [...endpoints].sort((a, b) => Number(a.status === 'Deleted') - Number(b.status === 'Deleted') || b.createdAt.localeCompare(a.createdAt));
  const view = (): WebhookEndpointsView => ({ endpoints: ordered(), maxEndpoints });
  const take = (kind: WebhookRequestKind) => {
    const answer = next[kind];
    delete next[kind];
    return answer?.();
  };
  const change = (id: string, kind: 'disable' | 'enable' | 'delete', code?: string) => {
    const endpoint = endpoints.find((e) => e.id === id);
    if (!endpoint) return problem(404, 'not-found');
    if (endpoint.status === 'Deleted') return problem(409, 'webhooks.deleted');
    const from = { disable: ['Active'], enable: ['Disabled'], delete: ['Active', 'Disabled'] }[kind];
    if (!from.includes(endpoint.status)) return problem(409, 'webhooks.already-changed');
    if (kind === 'enable') {
      if (!code) return problem(400, 'validation', { code: ['validation.required'] });
      if (code === '000000') return problem(401, 'auth.invalid-code');
      if (code === '999999') return problem(423, 'auth.locked');
    }
    const status = ({ disable: 'Disabled', enable: 'Active', delete: 'Deleted' } as const)[kind];
    endpoints = endpoints.map((e) => (e.id === id ? { ...e, status, statusChangedAt: '2026-12-07T11:00:00Z', statusChangedByName: 'Ada Admin' } : e));
    return HttpResponse.json({ id, status, at: '2026-12-07T11:00:00Z' });
  };
  return {
    get endpoints() {
      return endpoints;
    },
    respond(kind: WebhookRequestKind, answer: () => Response | Promise<Response>) {
      next[kind] = answer;
    },
    requests,
    handlers: [
      http.get(WEBHOOKS_URL, () => take('list') ?? HttpResponse.json(view())),
      http.post(WEBHOOKS_URL, async ({ request }) => {
        const body = (await request.json()) as { name: string; url: string; events: string[]; code: string };
        requests.push({ method: 'POST', url: WEBHOOKS_URL, body });
        const override = take('register');
        if (override) return override;
        const name = body.name.trim();
        const errors: Record<string, string[]> = {};
        if (name.length === 0) errors.name = ['validation.required'];
        else if ([...name].length > 100) errors.name = ['validation.too-long'];
        else if (/[\n\r]|\p{Zl}|\p{Zp}/u.test(name)) errors.name = ['webhooks.name-line-break'];
        if (body.url.length === 0) errors.url = ['validation.required'];
        else if (!body.url.startsWith('https://')) errors.url = ['webhooks.address-not-https'];
        else if (body.url.includes('#')) errors.url = ['webhooks.address-fragment'];
        else if (/^https:\/\/[^/]*@/.test(body.url)) errors.url = ['webhooks.address-user-info'];
        if (body.events.length === 0) errors.events = ['webhooks.event-required'];
        if (body.code.length === 0) errors.code = ['validation.required'];
        if (Object.keys(errors).length > 0) return problem(400, 'validation', errors);
        const live = endpoints.filter((e) => e.status !== 'Deleted');
        if (live.length >= maxEndpoints) return problem(409, 'webhooks.limit');
        if (live.some((e) => e.name.toLowerCase() === name.toLowerCase())) return problem(409, 'webhooks.name-taken');
        if (body.url.startsWith('https://10.')) return problem(400, 'webhooks.address-not-allowed');
        if (body.url.startsWith('https://nowhere.example.test')) return problem(400, 'webhooks.host-not-found');
        if (body.code === '000000') return problem(401, 'auth.invalid-code');
        if (body.code === '999999') return problem(423, 'auth.locked');
        registered += 1;
        const endpoint = aWebhookEndpoint({
          id: `new-${registered}`,
          name,
          address: body.url.includes('?') ? `${body.url.split('?')[0]}?…` : body.url,
          events: body.events as WebhookEndpoint['events'],
          createdAt: `2026-12-07T10:0${registered}:00Z`,
        });
        endpoints = [...endpoints, endpoint];
        return HttpResponse.json({ id: endpoint.id, secret: FAKE_WEBHOOK_SECRET });
      }),
      ...(['disable', 'enable', 'delete'] as const).map((kind) =>
        http.post(`${WEBHOOKS_URL}/:id/${kind}`, async ({ params, request }) => {
          const body = kind === 'enable' ? ((await request.json()) as { code: string }) : null;
          requests.push({ method: 'POST', url: `${WEBHOOKS_URL}/${String(params.id)}/${kind}`, body });
          return take(kind) ?? change(String(params.id), kind, body?.code);
        }),
      ),
      http.get(`${WEBHOOKS_URL}/:id/deliveries`, ({ params }) => {
        const override = take('deliveries');
        if (override) return override;
        const endpoint = endpoints.find((e) => e.id === params.id);
        if (!endpoint) return problem(404, 'not-found');
        return HttpResponse.json({
          endpoint: { id: endpoint.id, name: endpoint.name, address: endpoint.address, status: endpoint.status },
          deliveries: deliveries[endpoint.id] ?? [],
          shown: (deliveries[endpoint.id] ?? []).length,
        } satisfies WebhookDeliveriesView);
      }),
    ],
  };
}
