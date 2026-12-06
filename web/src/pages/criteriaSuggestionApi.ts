import { useCallback, useEffect, useRef, useState } from 'react';
import { ApiError, type ApiClient } from '../auth/apiClient';
import type { CriterionValues } from './criteriaApi';
import type { CriterionType } from './criterionBadges';
import { POSITIONS_URL, type PositionDetails } from './positionBadges';

/** One suggestion still to review (spec 0014): the engine's words, kept as written, and the posting passage it rests on. */
export interface CriterionSuggestion {
  id: string;
  text: string;
  type: CriterionType;
  note: string;
  passage: string;
}

/** The newest answer of the engine for a position: who made it, when, what was set aside, decided and still to review. */
export interface SuggestionRun {
  id: string;
  model: string;
  requestedAt: string;
  setAsideCount: number;
  accepted: number;
  acceptedWithChanges: number;
  dismissed: number;
  pending: CriterionSuggestion[];
}

export interface CriteriaSuggestions {
  latest: SuggestionRun | null;
}

export interface AcceptedSuggestion {
  position: PositionDetails;
  suggestions: CriteriaSuggestions;
}

/** Why the engine gave no answer (spec 0013's reasons); each has its own message. */
export const UNAVAILABLE_REASONS = ['NotConfigured', 'KeyRejected', 'ModelNotAvailable', 'Unreachable', 'RateLimited', 'TimeLimit', 'InvalidAnswer'] as const;
export type UnavailableReason = (typeof UNAVAILABLE_REASONS)[number];

export const ENGINE_UNAVAILABLE = 'engine-unavailable';

export const suggestionsUrl = (positionId: string) => `${POSITIONS_URL}/${encodeURIComponent(positionId)}/criteria-suggestions`;

export const suggestionUrl = (positionId: string, suggestionId: string) => `${suggestionsUrl(positionId)}/${encodeURIComponent(suggestionId)}`;

/** The requests of the converter (spec 0014). Accept sends the position's version, as every criteria change does. */
export const criteriaSuggestionApi = {
  get: (api: ApiClient, positionId: string) => api.request<CriteriaSuggestions>(suggestionsUrl(positionId)),
  suggest: (api: ApiClient, positionId: string, signal?: AbortSignal) =>
    api.request<CriteriaSuggestions>(suggestionsUrl(positionId), { method: 'POST', body: {}, signal }),
  /** Without values the suggestion is accepted as suggested; with them (Edit and accept) as written. */
  accept: (api: ApiClient, position: PositionDetails, suggestionId: string, values?: CriterionValues) =>
    api.request<AcceptedSuggestion>(`${suggestionUrl(position.id, suggestionId)}/accept`, { method: 'POST', body: { version: position.version, ...values } }),
  dismiss: (api: ApiClient, positionId: string, suggestionId: string) =>
    api.request<CriteriaSuggestions>(`${suggestionUrl(positionId, suggestionId)}/dismiss`, { method: 'POST', body: {} }),
};

/** The reason of an engine-unavailable answer, or none for any other error. */
export function unavailableReasonOf(error: unknown): UnavailableReason | undefined {
  if (!(error instanceof ApiError) || error.code !== ENGINE_UNAVAILABLE) return undefined;
  return (UNAVAILABLE_REASONS as readonly string[]).includes(error.reason ?? '') ? (error.reason as UnavailableReason) : 'Unreachable';
}

/** What the last request for suggestions ended with; shown and announced on the card, the earlier list kept below. */
export type AskOutcome =
  | { kind: 'done'; at: number }
  | { kind: 'unavailable'; reason: UnavailableReason; at: number }
  | { kind: 'refused'; code: 'notDraft' | 'postingEmpty' | 'limit'; at: number }
  | { kind: 'serverError'; at: number };

const ASK_REFUSALS: Record<string, 'notDraft' | 'postingEmpty' | 'limit'> = {
  'positions.not-draft': 'notDraft',
  'criteria-suggestions.posting-empty': 'postingEmpty',
  'criteria.limit': 'limit',
};

export type SuggestionsLoad = { kind: 'off' } | { kind: 'loading' } | { kind: 'error' } | { kind: 'loaded'; view: CriteriaSuggestions };

/**
 * The suggestions of one position as the page holds them (spec 0014): loaded with the page for HR on a draft,
 * asked for again on request (one request at a time; leaving the screen cancels it), and replaced by what
 * an accept or a dismissal answers.
 */
export function useCriteriaSuggestions(api: ApiClient, positionId: string | undefined, enabled: boolean) {
  const [load, setLoad] = useState<SuggestionsLoad>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [asking, setAsking] = useState(false);
  const [outcome, setOutcome] = useState<AskOutcome>();
  // A second press while a request runs is ignored here, before any state has rendered (0013's pattern).
  const inFlight = useRef<{ controller: AbortController | null }>({ controller: null });

  useEffect(() => {
    if (!enabled || !positionId) return;
    let current = true;
    criteriaSuggestionApi
      .get(api, positionId)
      .then((view) => {
        if (current) setLoad({ kind: 'loaded', view });
      })
      .catch(() => {
        if (current) setLoad({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, positionId, enabled, attempt]);

  // Leaving the screen cancels a running request (the server records it as Cancelled).
  useEffect(() => {
    const running = inFlight.current;
    return () => running.controller?.abort();
  }, []);

  const ask = useCallback(async () => {
    if (inFlight.current.controller || !positionId) return;
    const controller = new AbortController();
    inFlight.current.controller = controller;
    setAsking(true);
    setOutcome(undefined);
    try {
      const view = await criteriaSuggestionApi.suggest(api, positionId, controller.signal);
      if (controller.signal.aborted) return;
      setLoad({ kind: 'loaded', view });
      setOutcome((previous) => ({ kind: 'done', at: (previous?.at ?? 0) + 1 }));
    } catch (error) {
      if (controller.signal.aborted) return;
      const reason = unavailableReasonOf(error);
      const code = error instanceof ApiError ? error.code : undefined;
      const refused = code ? ASK_REFUSALS[code] : undefined;
      setOutcome((previous) => {
        const at = (previous?.at ?? 0) + 1;
        if (reason) return { kind: 'unavailable', reason, at };
        if (refused) return { kind: 'refused', code: refused, at };
        return { kind: 'serverError', at };
      });
    } finally {
      if (!controller.signal.aborted) {
        inFlight.current.controller = null;
        setAsking(false);
      }
    }
  }, [api, positionId]);

  const show = useCallback((view: CriteriaSuggestions) => setLoad({ kind: 'loaded', view }), []);
  const reload = useCallback(() => setAttempt((value) => value + 1), []);
  const retry = useCallback(() => {
    setLoad({ kind: 'loading' });
    setAttempt((value) => value + 1);
  }, []);

  return { load: enabled ? load : ({ kind: 'off' } as SuggestionsLoad), asking, outcome, ask, show, reload, retry };
}

export type CriteriaSuggestionsState = ReturnType<typeof useCriteriaSuggestions>;

/** The suggestions not yet reviewed of the newest answer, if any. */
export const pendingOf = (load: SuggestionsLoad) => (load.kind === 'loaded' ? (load.view.latest?.pending.length ?? 0) : 0);
