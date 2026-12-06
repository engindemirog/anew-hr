import { useCallback, useEffect, useRef, useState } from 'react';
import { ApiError, type ApiClient } from '../auth/apiClient';
import { unavailableReasonOf, type UnavailableReason } from './criteriaSuggestionApi';
import type { CriterionType } from './criterionBadges';
import type { Verdict } from './matchApi';
import { applicationUrl, rationaleLength } from './pipelineApi';

/** Why questions cannot be suggested now (spec 0018, Requirement 3), in the order the server checks them. */
export type KitRefusal = 'Archived' | 'RetentionEnded' | 'PositionNotOpen' | 'NoAssessment' | 'EvidenceDeleted' | 'NoUncertain';

/** Where a kit question came from: an engine suggestion accepted as it was or edited, or a person. */
export type KitQuestionOrigin = 'EngineAccepted' | 'EngineEdited' | 'Human';

/** An interviewer's finding on one criterion (spec 0018, BR-10): a person's record, never the engine's. */
export const FINDINGS = ['Met', 'NotMet', 'StillUnclear', 'NotCovered'] as const;
export type Finding = (typeof FINDINGS)[number];

export interface KitQuestion {
  id: string;
  question: string;
  /** None when a person left it empty. */
  listenFor: string | null;
  origin: KitQuestionOrigin;
  addedBy: string;
  addedAt: string;
}

/** An undecided engine suggestion of the newest answer (HR only). */
export interface KitSuggestion {
  id: string;
  question: string;
  listenFor: string;
}

/** One criterion of the position, its kit questions and (HR only) its undecided suggestions. */
export interface KitCriterion {
  criterionId: string;
  place: number;
  text: string;
  type: CriterionType;
  /** The verdict a person sees on the newest assessment (a human's where present); none without evidence. */
  verdict: Verdict | null;
  questions: KitQuestion[];
  suggestions: KitSuggestion[];
}

/** The newest answer of the engine (HR only). */
export interface KitRun {
  id: string;
  model: string;
  suggestedAt: string;
  suggestedBy: string;
  kept: number;
  setAsideByRules: number;
  setAsideProtected: number;
  undecided: number;
  fromEarlierAssessment: boolean;
}

export interface ScorecardSummary {
  id: string;
  author: string;
  mine: boolean;
  interviewDate: string;
  submittedAt: string;
  met: number;
  notMet: number;
  stillUnclear: number;
  notCovered: number;
}

/** The Interview kit card's answer (spec 0018), masked: the business id only. */
export interface InterviewKitView {
  applicationId: string;
  candidateBusinessId: string;
  archived: boolean;
  retentionEnded: boolean;
  /** HR only: whether questions may be asked now, and how many criteria are Uncertain as seen. */
  suggest: { unavailable: KitRefusal | null; uncertain: number } | null;
  run: KitRun | null;
  criteria: KitCriterion[];
  kitCount: number;
  scorecards: ScorecardSummary[];
  myScorecardId: string | null;
}

export interface ScorecardBlock {
  criterionId: string;
  place: number;
  criterionText: string;
  criterionType: CriterionType;
  finding: Finding;
  note: string | null;
}

/** A submitted scorecard, read-only. */
export interface ScorecardView {
  id: string;
  applicationId: string;
  candidateBusinessId: string;
  author: string;
  mine: boolean;
  interviewDate: string;
  submittedAt: string;
  blocks: ScorecardBlock[];
}

export interface ScorecardFindingInput {
  criterionId: string;
  finding: Finding | null;
  note: string;
}

/** Limits (spec 0018): question 10–500, listen-for 10–300, note at most 1000 (10–1000 for Met and Not met), 40 questions. */
export const QUESTION_MIN = 10;
export const QUESTION_MAX = 500;
export const LISTEN_FOR_MIN = 10;
export const LISTEN_FOR_MAX = 300;
export const NOTE_MIN = 10;
export const NOTE_MAX = 1000;
export const KIT_MAX = 40;
/** The interview date: today back to 90 days. */
export const INTERVIEW_DAYS_BACK = 90;

/** A text's length after trimming, counted as the server counts it (code points). */
export const textLength = rationaleLength;

/** Whether a finding needs a note of 10 to 1000 characters. */
export const needsNote = (finding: Finding | null) => finding === 'Met' || finding === 'NotMet';

export const interviewKitUrl = (applicationId: string) => `${applicationUrl(applicationId)}/interview-kit`;
export const questionRunsUrl = (applicationId: string) => `${applicationUrl(applicationId)}/interview-question-runs`;
export const kitSuggestionUrl = (suggestionId: string, action: 'accept' | 'dismiss') =>
  `/api/v1/interview-question-suggestions/${encodeURIComponent(suggestionId)}/${action}`;
export const kitQuestionsUrl = (applicationId: string) => `${interviewKitUrl(applicationId)}/questions`;
export const kitQuestionRemovalUrl = (questionId: string) => `/api/v1/interview-kit/questions/${encodeURIComponent(questionId)}/removal`;
export const scorecardsUrl = (applicationId: string) => `${applicationUrl(applicationId)}/scorecards`;
export const scorecardUrl = (scorecardId: string) => `/api/v1/scorecards/${encodeURIComponent(scorecardId)}`;

/** The screen addresses: the scorecard form under its application, and a submitted scorecard read-only. */
export const scorecardFormPath = (applicationId: string) => `/applications/${encodeURIComponent(applicationId)}/scorecard`;
export const scorecardPath = (applicationId: string, scorecardId: string) =>
  `/applications/${encodeURIComponent(applicationId)}/scorecards/${encodeURIComponent(scorecardId)}`;

export const kitApi = {
  get: (api: ApiClient, applicationId: string) => api.request<InterviewKitView>(interviewKitUrl(applicationId)),
  suggest: (api: ApiClient, applicationId: string, signal?: AbortSignal) =>
    api.request<InterviewKitView>(questionRunsUrl(applicationId), { method: 'POST', body: {}, signal }),
  /** Without texts, the suggestion is accepted as it is; with them, edited. */
  accept: (api: ApiClient, suggestionId: string, edited?: { question: string; listenFor: string }) =>
    api.request<InterviewKitView>(kitSuggestionUrl(suggestionId, 'accept'), { method: 'POST', body: edited ?? {} }),
  dismiss: (api: ApiClient, suggestionId: string) => api.request<InterviewKitView>(kitSuggestionUrl(suggestionId, 'dismiss'), { method: 'POST', body: {} }),
  add: (api: ApiClient, applicationId: string, body: { criterionId: string | null; question: string; listenFor: string }) =>
    api.request<InterviewKitView>(kitQuestionsUrl(applicationId), { method: 'POST', body }),
  remove: (api: ApiClient, questionId: string) => api.request<InterviewKitView>(kitQuestionRemovalUrl(questionId), { method: 'POST', body: {} }),
  submitScorecard: (api: ApiClient, applicationId: string, body: { interviewDate: string; replaces: string | null; findings: ScorecardFindingInput[] }) =>
    api.request<InterviewKitView>(scorecardsUrl(applicationId), { method: 'POST', body }),
  getScorecard: (api: ApiClient, scorecardId: string) => api.request<ScorecardView>(scorecardUrl(scorecardId)),
};

/** The refusals of a question request: the conditions of Requirement 3, "already running" and "changed meanwhile". */
export type SuggestRefusal = KitRefusal | 'Running' | 'Changed';

const SUGGEST_REFUSALS: Record<string, SuggestRefusal> = {
  'kit.archived': 'Archived',
  'kit.retention-ended': 'RetentionEnded',
  'kit.position-not-open': 'PositionNotOpen',
  'kit.no-assessment': 'NoAssessment',
  'kit.evidence-deleted': 'EvidenceDeleted',
  'kit.no-uncertain': 'NoUncertain',
  'kit.running': 'Running',
  'kit.changed': 'Changed',
};

/** Why a decision on a suggestion or a question was refused; all but a server error offer Reload. */
export type KitActionRefusal = 'changed' | 'decided' | 'replaced' | 'full' | 'archived' | 'retentionEnded' | 'serverError';

const ACTION_REFUSALS: Record<string, KitActionRefusal> = {
  'kit.changed': 'changed',
  'not-found': 'changed',
  'kit.decided': 'decided',
  'kit.replaced': 'replaced',
  'kit.full': 'full',
  'kit.archived': 'archived',
  'kit.retention-ended': 'retentionEnded',
};

export const actionRefusalOf = (error: unknown): KitActionRefusal => {
  const code = error instanceof ApiError ? error.code : undefined;
  return (code && ACTION_REFUSALS[code]) || 'serverError';
};

/** What the last question request ended with; shown and announced on the card, the earlier list kept. */
export type SuggestOutcome =
  | { kind: 'done'; at: number }
  | { kind: 'unavailable'; reason: UnavailableReason; at: number }
  | { kind: 'refused'; code: SuggestRefusal; at: number }
  | { kind: 'serverError'; at: number };

export type KitLoad = { kind: 'loading' } | { kind: 'error' } | { kind: 'loaded'; view: InterviewKitView };

/**
 * The interview kit of one application as the page holds it (spec 0018): loaded with the screen, questions asked on
 * request (one request at a time; leaving the screen cancels it), and replaced by what each decision answers.
 */
export function useInterviewKit(api: ApiClient, applicationId: string) {
  const [load, setLoad] = useState<KitLoad>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [suggesting, setSuggesting] = useState(false);
  const [outcome, setOutcome] = useState<SuggestOutcome>();
  // A second press while a request runs is ignored here, before any state has rendered (spec 0014's pattern).
  const inFlight = useRef<{ controller: AbortController | null }>({ controller: null });

  useEffect(() => {
    let current = true;
    kitApi
      .get(api, applicationId)
      .then((view) => {
        if (current) setLoad({ kind: 'loaded', view });
      })
      .catch(() => {
        if (current) setLoad({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, applicationId, attempt]);

  useEffect(() => {
    const running = inFlight.current;
    return () => running.controller?.abort();
  }, []);

  const suggest = useCallback(async () => {
    if (inFlight.current.controller) return;
    const controller = new AbortController();
    inFlight.current.controller = controller;
    setSuggesting(true);
    setOutcome(undefined);
    try {
      const view = await kitApi.suggest(api, applicationId, controller.signal);
      if (controller.signal.aborted) return;
      setLoad({ kind: 'loaded', view });
      setOutcome((previous) => ({ kind: 'done', at: (previous?.at ?? 0) + 1 }));
    } catch (error) {
      if (controller.signal.aborted) return;
      const reason = unavailableReasonOf(error);
      const code = error instanceof ApiError ? error.code : undefined;
      const refused = code ? SUGGEST_REFUSALS[code] : undefined;
      setOutcome((previous) => {
        const at = (previous?.at ?? 0) + 1;
        if (reason) return { kind: 'unavailable', reason, at };
        if (refused) return { kind: 'refused', code: refused, at };
        return { kind: 'serverError', at };
      });
    } finally {
      if (!controller.signal.aborted) {
        inFlight.current.controller = null;
        setSuggesting(false);
      }
    }
  }, [api, applicationId]);

  const show = useCallback((view: InterviewKitView) => setLoad({ kind: 'loaded', view }), []);
  const reload = useCallback(() => setAttempt((value) => value + 1), []);
  const retry = useCallback(() => {
    setLoad({ kind: 'loading' });
    setAttempt((value) => value + 1);
  }, []);

  return { load, suggesting, outcome, suggest, show, reload, retry };
}

export type InterviewKitState = ReturnType<typeof useInterviewKit>;

/** Today as the interview date input writes it (yyyy-mm-dd, local). */
export function isoDay(date: Date): string {
  const pad = (value: number) => String(value).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** The id of a criterion's group in the kit card: the Criteria match card's "→ n interview questions" links to it. */
export const kitGroupId = (criterionId: string) => `kit-criterion-${criterionId}`;
