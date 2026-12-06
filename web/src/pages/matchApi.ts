import { useCallback, useEffect, useRef, useState } from 'react';
import { ApiError, type ApiClient } from '../auth/apiClient';
import { unavailableReasonOf, type UnavailableReason } from './criteriaSuggestionApi';
import type { CriterionType } from './criterionBadges';
import { APPLICATIONS_URL, applicationUrl, rationaleLength } from './pipelineApi';

/** The engine's verdict on one criterion (spec 0016, BR-02): never a score, never "partly". */
export const VERDICTS = ['Met', 'NotMet', 'Uncertain'] as const;
export type Verdict = (typeof VERDICTS)[number];

/** Why an application cannot be assessed now (Requirement 3), in the order the server checks them. */
export type MatchRefusal = 'Archived' | 'RetentionEnded' | 'PositionNotOpen' | 'NoCriteria' | 'NoCv' | 'NoText';

/** What is left of the words an assessment quoted (AC-8): all of them, or none since the CV was replaced or removed or its retention ended. */
export type MatchEvidenceState = 'Present' | 'CvReplaced' | 'CvRemoved' | 'RetentionEnded';

/** A passage of the masked CV text exactly as it stands there, with its page (none for a DOCX). */
export interface MatchPassage {
  text: string;
  page: number | null;
}

export interface HumanVerdictView {
  verdict: Verdict;
  note: string;
  actorName: string;
  at: string;
}

/** One row: the criterion as it stood, the verdict shown, the passages and the explanation, and a person's verdict if any. */
export interface MatchRow {
  criterionId: string;
  place: number;
  criterionText: string;
  criterionType: CriterionType;
  verdict: Verdict;
  /** Shown as Uncertain because the engine's passage was not found in the CV. */
  passageNotFound: boolean;
  explanation: string;
  passages: MatchPassage[];
  humanVerdict: HumanVerdictView | null;
}

export interface MatchSummary {
  met: number;
  total: number;
  uncertain: number;
  byPerson: number;
}

export interface MatchAssessmentDetails {
  id: string;
  model: string;
  engineVersion: string;
  earlierEngineVersion: boolean;
  assessedAt: string;
  assessedBy: string;
  evidence: MatchEvidenceState;
  summary: MatchSummary | null;
  rows: MatchRow[];
}

/** The card's answer (spec 0016): the newest assessment, if any, and why a new one cannot be asked now, if so. */
export interface MatchAssessmentView {
  applicationId: string;
  candidateBusinessId: string;
  unavailable: MatchRefusal | null;
  assessment: MatchAssessmentDetails | null;
}

/** A human verdict's note: 10 to 1000 characters after trimming, counted as the server counts them (code points). */
export const NOTE_MIN = 10;
export const NOTE_MAX = 1000;
export const noteLength = rationaleLength;

export const matchAssessmentUrl = (applicationId: string) => `${applicationUrl(applicationId)}/match-assessment`;

export const humanVerdictsUrl = (assessmentId: string, criterionId: string) =>
  `/api/v1/match-assessments/${encodeURIComponent(assessmentId)}/criteria/${encodeURIComponent(criterionId)}/human-verdicts`;

export const matchApi = {
  get: (api: ApiClient, applicationId: string) => api.request<MatchAssessmentView>(matchAssessmentUrl(applicationId)),
  assess: (api: ApiClient, applicationId: string, signal?: AbortSignal) =>
    api.request<MatchAssessmentView>(`${APPLICATIONS_URL}/${encodeURIComponent(applicationId)}/match-assessments`, { method: 'POST', body: {}, signal }),
  recordHumanVerdict: (api: ApiClient, assessmentId: string, criterionId: string, verdict: Verdict | null, note: string) =>
    api.request<MatchAssessmentView>(humanVerdictsUrl(assessmentId, criterionId), { method: 'POST', body: { verdict, note } }),
};

/** The refusals of an assessment request, by their codes; "already running" and "changed meanwhile" have no reason of their own on the view. */
export type AssessRefusal = MatchRefusal | 'Running' | 'Changed';

const ASSESS_REFUSALS: Record<string, AssessRefusal> = {
  'match.archived': 'Archived',
  'match.retention-ended': 'RetentionEnded',
  'match.position-not-open': 'PositionNotOpen',
  'match.no-criteria': 'NoCriteria',
  'match.no-cv': 'NoCv',
  'match.no-text': 'NoText',
  'match.running': 'Running',
  'match.changed': 'Changed',
};

/** What the last assessment request ended with; shown and announced on the card, the earlier assessment kept below. */
export type AssessOutcome =
  | { kind: 'done'; at: number }
  | { kind: 'unavailable'; reason: UnavailableReason; at: number }
  | { kind: 'refused'; code: AssessRefusal; at: number }
  | { kind: 'serverError'; at: number };

export type MatchLoad = { kind: 'loading' } | { kind: 'error' } | { kind: 'loaded'; view: MatchAssessmentView };

/**
 * The match matrix of one application as the page holds it (spec 0016): loaded with the screen, assessed on request
 * (one request at a time; leaving the screen cancels it, which the server records as Cancelled), and replaced by what a
 * human verdict answers.
 */
export function useMatchAssessment(api: ApiClient, applicationId: string) {
  const [load, setLoad] = useState<MatchLoad>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [assessing, setAssessing] = useState(false);
  const [outcome, setOutcome] = useState<AssessOutcome>();
  // A second press while a request runs is ignored here, before any state has rendered (spec 0014's pattern).
  const inFlight = useRef<{ controller: AbortController | null }>({ controller: null });

  useEffect(() => {
    let current = true;
    matchApi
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

  const assess = useCallback(async () => {
    if (inFlight.current.controller) return;
    const controller = new AbortController();
    inFlight.current.controller = controller;
    setAssessing(true);
    setOutcome(undefined);
    try {
      const view = await matchApi.assess(api, applicationId, controller.signal);
      if (controller.signal.aborted) return;
      setLoad({ kind: 'loaded', view });
      setOutcome((previous) => ({ kind: 'done', at: (previous?.at ?? 0) + 1 }));
    } catch (error) {
      if (controller.signal.aborted) return;
      const reason = unavailableReasonOf(error);
      const code = error instanceof ApiError ? error.code : undefined;
      const refused = code ? ASSESS_REFUSALS[code] : undefined;
      setOutcome((previous) => {
        const at = (previous?.at ?? 0) + 1;
        if (reason) return { kind: 'unavailable', reason, at };
        if (refused) return { kind: 'refused', code: refused, at };
        return { kind: 'serverError', at };
      });
    } finally {
      if (!controller.signal.aborted) {
        inFlight.current.controller = null;
        setAssessing(false);
      }
    }
  }, [api, applicationId]);

  const show = useCallback((view: MatchAssessmentView) => setLoad({ kind: 'loaded', view }), []);
  const reload = useCallback(() => setAttempt((value) => value + 1), []);
  const retry = useCallback(() => {
    setLoad({ kind: 'loading' });
    setAttempt((value) => value + 1);
  }, []);

  return { load, assessing, outcome, assess, show, reload, retry };
}

export type MatchAssessmentState = ReturnType<typeof useMatchAssessment>;
