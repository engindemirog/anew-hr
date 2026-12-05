import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { criteriaSuggestionApi, type AcceptedSuggestion, type CriteriaSuggestionsState, type CriterionSuggestion, type SuggestionRun } from './criteriaSuggestionApi';
import { CriterionTypeBadge, EngineSuggestionPill } from './criterionBadges';
import { CriterionDialog } from './CriterionDialog';
import { useModelName } from './engineBadges';
import type { PositionDetails } from './positionBadges';

/** Why a decision on a row was refused; the card says so, with Reload where the view is outdated. */
type RowRefusal = 'changed' | 'notDraft' | 'limit' | 'duplicate' | 'decided' | 'replaced' | 'serverError';

const ROW_REFUSALS: Record<string, RowRefusal> = {
  'positions.changed': 'changed',
  'positions.not-draft': 'notDraft',
  'criteria.limit': 'limit',
  'criteria.duplicate': 'duplicate',
  'criteria-suggestions.decided': 'decided',
  'criteria-suggestions.replaced': 'replaced',
  'not-found': 'replaced',
};

/** Where focus goes once the new list is shown: the next row's Accept, or the heading when none is left. */
type FocusTarget = { kind: 'row'; index: number } | { kind: 'heading' };

interface SuggestionsCardProps {
  position: PositionDetails;
  suggestions: CriteriaSuggestionsState;
  /** A suggestion was accepted: the position's details it answered, with the new criterion and version. */
  onAccepted: (position: PositionDetails) => void;
  /** The view was outdated: load the position again. */
  onReload: () => void;
}

/**
 * Position details → Engine suggestions (spec 0014, Requirements 3–6): the engine's newest answer under the
 * Criteria card, each suggestion drawn like a criterion row with the violet ENGINE SUGGESTION pill and the
 * posting passage it rests on. HR accepts, edits and accepts, or dismisses each one; nothing becomes a
 * criterion without that. A request's result, the engine being unavailable and every refusal are announced.
 */
export function SuggestionsCard({ position, suggestions, onAccepted, onReload }: SuggestionsCardProps) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const modelName = useModelName();
  const headingId = useId();
  const { load, asking, outcome } = suggestions;
  const [working, setWorking] = useState<string>();
  const [refusal, setRefusal] = useState<{ kind: RowRefusal; at: number }>();
  const [announcement, setAnnouncement] = useState<{ text: string; at: number }>();
  const [editing, setEditing] = useState<CriterionSuggestion>();
  // A second press while a decision is sent is ignored before any state has rendered; the buttons keep focus.
  const deciding = useRef(false);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const listRef = useRef<HTMLOListElement>(null);
  const alertRef = useRef<HTMLParagraphElement>(null);
  const focusTarget = useRef<FocusTarget>(undefined);

  // After the new list is drawn (and a closing dialog has given focus back), focus lands where the spec says.
  useEffect(() => {
    const target = focusTarget.current;
    if (!target) return;
    focusTarget.current = undefined;
    const accepts = listRef.current?.querySelectorAll<HTMLElement>('.suggestion-accept');
    if (target.kind === 'row' && accepts && accepts.length > 0) accepts[Math.min(target.index, accepts.length - 1)].focus();
    else headingRef.current?.focus();
  });

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  if (load.kind === 'off') return null;
  const run: SuggestionRun | null = load.kind === 'loaded' ? load.view.latest : null;
  const failed = outcome && outcome.kind !== 'done' ? outcome : undefined;
  const visible = load.kind !== 'loaded' || run !== null || failed !== undefined;

  const announce = (text: string) => setAnnouncement((previous) => ({ text, at: (previous?.at ?? 0) + 1 }));
  const when = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));

  function leaving(suggestion: CriterionSuggestion, next: { latest: SuggestionRun | null }) {
    const index = run?.pending.findIndex((s) => s.id === suggestion.id) ?? 0;
    focusTarget.current = (next.latest?.pending.length ?? 0) > 0 ? { kind: 'row', index: Math.max(index, 0) } : { kind: 'heading' };
    setRefusal(undefined);
  }

  function refused(error: unknown) {
    const code = error instanceof ApiError ? error.code : undefined;
    setRefusal((previous) => ({ kind: (code && ROW_REFUSALS[code]) || 'serverError', at: (previous?.at ?? 0) + 1 }));
  }

  function accepted(suggestion: CriterionSuggestion, result: AcceptedSuggestion, text: string) {
    leaving(suggestion, result.suggestions);
    announce(t('suggestions.accepted', { text }));
    suggestions.show(result.suggestions);
    onAccepted(result.position);
  }

  async function decide(suggestion: CriterionSuggestion, kind: 'accept' | 'dismiss') {
    if (deciding.current) return;
    deciding.current = true;
    setWorking(suggestion.id);
    try {
      if (kind === 'accept') {
        accepted(suggestion, await criteriaSuggestionApi.accept(api, position, suggestion.id), suggestion.text);
      } else {
        const next = await criteriaSuggestionApi.dismiss(api, position.id, suggestion.id);
        leaving(suggestion, next);
        announce(t('suggestions.dismissed', { text: suggestion.text }));
        suggestions.show(next);
      }
    } catch (error) {
      refused(error);
    } finally {
      deciding.current = false;
      setWorking(undefined);
    }
  }

  function reload() {
    focusTarget.current = { kind: 'heading' };
    setRefusal(undefined);
    suggestions.reload();
    onReload();
  }

  const pending = run?.pending ?? [];
  const decided = run ? run.accepted + run.acceptedWithChanges + run.dismissed : 0;
  // The result of a request, read out once it is on screen (Accessibility: the result is announced).
  const result =
    outcome?.kind === 'done' && run
      ? [
          pending.length > 0 ? t('suggestions.resultCount', { count: pending.length }) : t('suggestions.noneFound'),
          run.setAsideCount > 0 ? t('suggestions.setAside', { count: run.setAsideCount }) : '',
        ]
          .filter(Boolean)
          .join(' ')
      : undefined;

  return (
    <>
      <div role="status" aria-live="polite" className="suggestions-status visually-hidden">
        {asking && <span>{t('suggestions.running')}</span>}
        {result && <span key={`result-${outcome?.at}`}>{result}</span>}
        {announcement && <span key={`decision-${announcement.at}`}>{announcement.text}</span>}
      </div>
      {visible && (
        <section className="card suggestions-card" aria-labelledby={headingId} aria-busy={asking || undefined}>
          <div className="suggestions-card-header">
            <h3 id={headingId} tabIndex={-1} ref={headingRef} className="card-title suggestions-card-title">
              {t('suggestions.heading')}
              {pending.length > 0 && (
                <>
                  {' · '}
                  <span className="suggestions-counts">{t('suggestions.toReview', { count: pending.length })}</span>
                </>
              )}
            </h3>
            {run && <p className="suggestions-meta">{t('suggestions.madeBy', { model: modelName(run.model), time: when(run.requestedAt) })}</p>}
          </div>
          {failed && (
            <div className="suggestions-message form-message-row">
              <p role="alert" className="form-message form-message-error" key={failed.at}>
                {failed.kind === 'unavailable'
                  ? t(`suggestions.unavailable.${failed.reason}`)
                  : failed.kind === 'refused'
                    ? t(`suggestions.askRefused.${failed.code}`)
                    : t('suggestions.askError')}
              </p>
              {failed.kind === 'refused' && failed.code !== 'postingEmpty' && (
                <button type="button" className="button-secondary" onClick={reload}>
                  {t('suggestions.reload')}
                </button>
              )}
            </div>
          )}
          {load.kind === 'loading' && <p className="suggestions-line">{t('suggestions.loading')}</p>}
          {load.kind === 'error' && (
            <div className="suggestions-message form-message-row">
              <p className="form-message form-message-error">{t('suggestions.loadError')}</p>
              <button type="button" className="button-secondary" onClick={suggestions.retry}>
                {t('suggestions.retry')}
              </button>
            </div>
          )}
          {run && run.setAsideCount > 0 && <p className="suggestions-line">{t('suggestions.setAside', { count: run.setAsideCount })}</p>}
          {refusal && (
            <div className="suggestions-message form-message-row">
              <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
                {t(`suggestions.refused.${refusal.kind}`)}
              </p>
              {refusal.kind !== 'serverError' && (
                <button type="button" className="button-secondary" onClick={reload}>
                  {t('suggestions.reload')}
                </button>
              )}
            </div>
          )}
          {run && pending.length === 0 && (
            <p className="suggestions-empty">
              {decided > 0
                ? t('suggestions.allReviewed', { accepted: String(run.accepted + run.acceptedWithChanges), dismissed: String(run.dismissed) })
                : t('suggestions.noneFound')}
            </p>
          )}
          {pending.length > 0 && (
            <ol ref={listRef} className="suggestion-list" aria-labelledby={headingId}>
              {pending.map((suggestion) => (
                <li key={suggestion.id} className="suggestion-row" data-suggestion={suggestion.id} aria-busy={working === suggestion.id || undefined}>
                  <div className="suggestion-main">
                    {/* The engine's words in text nodes: markup shows as written, never interpreted; the posting's language (BR-12c). */}
                    <span className="criterion-text">{suggestion.text}</span> <CriterionTypeBadge type={suggestion.type} /> <EngineSuggestionPill />
                  </div>
                  <p className="criterion-note suggestion-note">{suggestion.note}</p>
                  <p className="suggestion-passage">{t('suggestions.passage', { passage: suggestion.passage })}</p>
                  <div role="group" aria-label={t('suggestions.rowActions', { text: suggestion.text })} className="suggestion-actions">
                    <button
                      type="button"
                      className="button-primary button-inline suggestion-accept"
                      aria-label={t('suggestions.acceptLabel', { text: suggestion.text })}
                      aria-disabled={working ? true : undefined}
                      aria-busy={working === suggestion.id || undefined}
                      onClick={() => void decide(suggestion, 'accept')}
                    >
                      {t('suggestions.accept')}
                    </button>
                    <button
                      type="button"
                      className="button-secondary suggestion-edit"
                      aria-label={t('suggestions.editLabel', { text: suggestion.text })}
                      aria-disabled={working ? true : undefined}
                      onClick={() => {
                        if (!deciding.current) setEditing(suggestion);
                      }}
                    >
                      {t('suggestions.edit')}
                    </button>
                    <button
                      type="button"
                      className="button-secondary suggestion-dismiss"
                      aria-label={t('suggestions.dismissLabel', { text: suggestion.text })}
                      aria-disabled={working ? true : undefined}
                      onClick={() => void decide(suggestion, 'dismiss')}
                    >
                      {t('suggestions.dismiss')}
                    </button>
                  </div>
                </li>
              ))}
            </ol>
          )}
          <p className="suggestions-notice">{t('suggestions.notice')}</p>
        </section>
      )}
      {editing && (
        <CriterionDialog
          position={position}
          accept={{
            suggestion: editing,
            onAccepted: (result, text) => {
              setEditing(undefined);
              accepted(editing, result, text);
            },
          }}
          onClose={() => setEditing(undefined)}
          onSaved={() => setEditing(undefined)}
          onReload={() => {
            setEditing(undefined);
            reload();
          }}
        />
      )}
    </>
  );
}
