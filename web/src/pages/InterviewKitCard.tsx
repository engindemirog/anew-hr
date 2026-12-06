import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useAuth } from '../auth/useAuth';
import { CriterionTypeBadge, EngineSuggestionPill } from './criterionBadges';
import { useModelName } from './engineBadges';
import {
  actionRefusalOf,
  kitApi,
  kitGroupId,
  scorecardFormPath,
  scorecardPath,
  type InterviewKitState,
  type InterviewKitView,
  type KitActionRefusal,
  type KitCriterion,
  type KitQuestion,
  type KitSuggestion,
} from './kitApi';
import { QuestionDialog } from './QuestionDialog';
import { VerdictPill } from './verdictBadges';

/** Where focus goes once the new kit is shown: the next row's first action in the group, else its heading, else the card's. */
type FocusTarget = { criterionId: string; index: number } | { kind: 'heading' };

type Editing = { kind: 'add' } | { kind: 'accept'; suggestion: KitSuggestion; criterion: KitCriterion };

interface InterviewKitCardProps {
  kit: InterviewKitState;
  /** HR decides suggestions and changes the kit; a Hiring Manager reads it (spec 0018, Requirement 8). */
  canEdit: boolean;
}

/**
 * Application → Interview kit (spec 0018, Requirements 5–8), below the Criteria match card: one group per criterion
 * with questions or suggestions, in the criteria's order — the bold criterion with its type and the row's verdict on
 * the left, the numbered kit questions with their listen-for lines and, for HR, the undecided suggestions with the
 * violet ENGINE SUGGESTION pill on the right. HR accepts, edits and accepts, dismisses, removes and adds; the Scorecards
 * section lists the submitted scorecards and opens the scorecard screen. Results, refusals and the engine being
 * unavailable are announced.
 */
export function InterviewKitCard({ kit, canEdit }: InterviewKitCardProps) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const modelName = useModelName();
  const headingId = useId();
  const scorecardsId = useId();
  const { load, suggesting, outcome } = kit;
  const [working, setWorking] = useState<string>();
  const [refusal, setRefusal] = useState<{ kind: KitActionRefusal; at: number }>();
  const [announcement, setAnnouncement] = useState<{ text: string; at: number }>();
  const [editing, setEditing] = useState<Editing>();
  // A second press while a decision is sent is ignored before any state has rendered; the buttons keep focus.
  const deciding = useRef(false);
  const cardRef = useRef<HTMLElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const alertRef = useRef<HTMLParagraphElement>(null);
  const focusTarget = useRef<FocusTarget>(undefined);

  // After the new kit is drawn (and a closing dialog has given focus back), focus lands where the spec says.
  useEffect(() => {
    const target = focusTarget.current;
    if (!target || editing) return;
    focusTarget.current = undefined;
    if ('criterionId' in target) {
      const group = cardRef.current?.querySelector<HTMLElement>(`[data-kit-group="${target.criterionId}"]`);
      const rows = group ? Array.from(group.querySelectorAll<HTMLElement>('.kit-item')) : [];
      const row = rows[Math.min(target.index, rows.length - 1)];
      const action = row?.querySelector<HTMLElement>('button');
      if (action) action.focus();
      else if (group) group.querySelector<HTMLElement>('.kit-group-heading')?.focus();
      else headingRef.current?.focus();
    } else {
      headingRef.current?.focus();
    }
  });

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  // The add button leaves nothing behind, but a suggest request's result may replace every row: the heading takes focus
  // only if focus fell to the page body.
  useEffect(() => {
    if (outcome?.kind === 'done' && (!document.activeElement || document.activeElement === document.body)) headingRef.current?.focus();
  }, [outcome]);

  const view: InterviewKitView | undefined = load.kind === 'loaded' ? load.view : undefined;
  const failed = outcome && outcome.kind !== 'done' ? outcome : undefined;
  const run = view?.run ?? null;
  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  const interviewDay = (date: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(`${date}T00:00:00Z`));
  const announce = (text: string) => setAnnouncement((previous) => ({ text, at: (previous?.at ?? 0) + 1 }));
  const groups = view ? view.criteria.filter((c) => c.questions.length > 0 || (canEdit && c.suggestions.length > 0)) : [];
  const changeable = canEdit && view !== undefined && !view.archived && !view.retentionEnded;

  const setAsideLines = run
    ? [
        run.setAsideByRules > 0 ? t('kit.setAsideRules', { count: run.setAsideByRules }) : '',
        run.setAsideProtected > 0 ? t('kit.setAsideProtected', { count: run.setAsideProtected }) : '',
      ].filter(Boolean)
    : [];
  const result =
    outcome?.kind === 'done' && run
      ? [run.kept > 0 ? t('kit.resultCount', { count: run.kept }) : t('kit.noneUsable'), ...setAsideLines].join(' ')
      : undefined;

  function leaving(criterionId: string, index: number) {
    focusTarget.current = { criterionId, index };
    setRefusal(undefined);
  }

  async function act(key: string, criterion: KitCriterion, index: number, request: () => Promise<InterviewKitView>, done: string) {
    if (deciding.current) return;
    deciding.current = true;
    setWorking(key);
    try {
      const next = await request();
      leaving(criterion.criterionId, index);
      announce(done);
      kit.show(next);
    } catch (error) {
      setRefusal((previous) => ({ kind: actionRefusalOf(error), at: (previous?.at ?? 0) + 1 }));
    } finally {
      deciding.current = false;
      setWorking(undefined);
    }
  }

  function reload() {
    focusTarget.current = { kind: 'heading' };
    setRefusal(undefined);
    kit.reload();
  }

  const busy = working !== undefined;

  return (
    <>
      <div role="status" aria-live="polite" className="visually-hidden">
        {suggesting && <span>{t('kit.running')}</span>}
        {result && <span key={`result-${outcome?.at}`}>{result}</span>}
        {announcement && <span key={`done-${announcement.at}`}>{announcement.text}</span>}
      </div>
      <section ref={cardRef} className="card kit-card" aria-labelledby={headingId} aria-busy={suggesting || undefined}>
        <div className="kit-card-header">
          <h3 id={headingId} tabIndex={-1} ref={headingRef} className="card-title">
            {view && !view.retentionEnded ? t('kit.headingCount', { count: view.kitCount }) : t('kit.heading')}
          </h3>
          {changeable && (
            <button type="button" className="button-secondary kit-add" aria-disabled={busy || undefined} onClick={() => !deciding.current && setEditing({ kind: 'add' })}>
              {t('kit.add')}
            </button>
          )}
        </div>
        {failed && (
          <div className="kit-message form-message-row">
            <p role="alert" className="form-message form-message-error" key={failed.at}>
              {failed.kind === 'unavailable'
                ? t(`kit.unavailable.${failed.reason}`)
                : failed.kind === 'refused'
                  ? t(`kit.refused.${failed.code}`)
                  : t('kit.suggestError')}
            </p>
            {failed.kind === 'refused' && failed.code !== 'Running' && (
              <button type="button" className="button-secondary" onClick={reload}>
                {t('kit.reload')}
              </button>
            )}
          </div>
        )}
        {load.kind === 'loading' && <p className="kit-line">{t('kit.loading')}</p>}
        {load.kind === 'error' && (
          <div className="kit-message form-message-row">
            <p className="form-message form-message-error">{t('kit.loadError')}</p>
            <button type="button" className="button-secondary" onClick={kit.retry}>
              {t('kit.retry')}
            </button>
          </div>
        )}
        {view?.retentionEnded && <p className="kit-line">{t('kit.retentionEnded')}</p>}
        {refusal && (
          <div className="kit-message form-message-row">
            <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
              {t(`kit.actionRefused.${refusal.kind}`)}
            </p>
            {refusal.kind !== 'serverError' && (
              <button type="button" className="button-secondary" onClick={reload}>
                {t('kit.reload')}
              </button>
            )}
          </div>
        )}
        {view && !view.retentionEnded && (
          <>
            {canEdit && run && (
              <div className="kit-run">
                <p className="kit-meta">{t('kit.madeBy', { model: modelName(run.model), date: day(run.suggestedAt) })}</p>
                {setAsideLines.map((line) => (
                  <p key={line} className="kit-meta">
                    {line}
                  </p>
                ))}
                {run.fromEarlierAssessment && <p className="kit-meta">{t('kit.fromEarlier')}</p>}
                {run.kept === 0 && <p className="kit-meta">{t('kit.noneUsable')}</p>}
                {run.kept > 0 && run.undecided === 0 && <p className="kit-meta">{t('kit.allReviewed')}</p>}
              </div>
            )}
            {groups.length === 0 && <p className="kit-line">{t('kit.empty')}</p>}
            {groups.map((criterion) => (
              <KitGroup
                key={criterion.criterionId}
                criterion={criterion}
                canEdit={changeable}
                showSuggestions={canEdit}
                working={working}
                onRemove={(question, index) =>
                  void act(question.id, criterion, index, () => kitApi.remove(api, question.id), t('kit.removed', { question: question.question }))
                }
                onAccept={(suggestion, index) =>
                  void act(suggestion.id, criterion, index, () => kitApi.accept(api, suggestion.id), t('kit.accepted', { question: suggestion.question }))
                }
                onDismiss={(suggestion, index) =>
                  void act(suggestion.id, criterion, index, () => kitApi.dismiss(api, suggestion.id), t('kit.dismissed', { question: suggestion.question }))
                }
                onEdit={(suggestion) => {
                  if (!deciding.current) setEditing({ kind: 'accept', suggestion, criterion });
                }}
              />
            ))}
            <Scorecards view={view} headingId={scorecardsId} interviewDay={interviewDay} />
          </>
        )}
        <p className="kit-notice">{t('kit.notice')}</p>
      </section>
      {editing && view && (
        <QuestionDialog
          applicationId={view.applicationId}
          criteria={view.criteria}
          accept={editing.kind === 'accept' ? { suggestion: editing.suggestion, criterion: editing.criterion } : undefined}
          onClose={() => setEditing(undefined)}
          onSaved={(next, question) => {
            if (editing.kind === 'accept') {
              const index = editing.criterion.questions.length + editing.criterion.suggestions.findIndex((s) => s.id === editing.suggestion.id);
              leaving(editing.criterion.criterionId, Math.max(index, 0));
              announce(t('kit.accepted', { question }));
            } else {
              announce(t('kit.added', { question }));
            }
            kit.show(next);
            setEditing(undefined);
          }}
          onReload={() => {
            setEditing(undefined);
            reload();
          }}
        />
      )}
    </>
  );
}

interface KitGroupProps {
  criterion: KitCriterion;
  canEdit: boolean;
  showSuggestions: boolean;
  working: string | undefined;
  onRemove: (question: KitQuestion, index: number) => void;
  onAccept: (suggestion: KitSuggestion, index: number) => void;
  onDismiss: (suggestion: KitSuggestion, index: number) => void;
  onEdit: (suggestion: KitSuggestion) => void;
}

/** One criterion's group: the criterion, its type and verdict left; its questions, then its suggestions, as a list named by it. */
function KitGroup({ criterion, canEdit, showSuggestions, working, onRemove, onAccept, onDismiss, onEdit }: KitGroupProps) {
  const { t } = useTranslation();
  const headingId = useId();
  const busy = working !== undefined;
  const suggestions = showSuggestions ? criterion.suggestions : [];
  const origin = (question: KitQuestion) =>
    question.origin === 'Human'
      ? t('kit.addedBy', { name: question.addedBy })
      : question.origin === 'EngineEdited'
        ? t('kit.fromSuggestionEdited')
        : t('kit.fromSuggestion');

  return (
    <div className="kit-group" id={kitGroupId(criterion.criterionId)} data-kit-group={criterion.criterionId}>
      <div className="match-row-criterion">
        <h4 id={headingId} tabIndex={-1} className="kit-group-heading match-criterion-text">
          {criterion.text}
        </h4>
        <span className="match-row-badges">
          <CriterionTypeBadge type={criterion.type} /> {criterion.verdict && <VerdictPill verdict={criterion.verdict} />}
        </span>
      </div>
      <ol className="kit-items" aria-labelledby={headingId}>
        {criterion.questions.map((question, index) => {
          const number = String(index + 1);
          return (
            <li key={question.id} className="kit-item kit-question" aria-busy={working === question.id || undefined}>
              <p className="kit-question-text">
                <span className="kit-number">{t('kit.number', { number })}</span> {question.question}
              </p>
              {question.listenFor && <p className="kit-listen">{t('kit.listenFor', { text: question.listenFor })}</p>}
              <p className="kit-origin">{origin(question)}</p>
              {canEdit && (
                <div className="kit-actions">
                  <button
                    type="button"
                    className="button-secondary kit-small"
                    aria-label={t('kit.removeLabel', { number, criterion: criterion.text })}
                    aria-disabled={busy || undefined}
                    aria-busy={working === question.id || undefined}
                    onClick={() => !busy && onRemove(question, index)}
                  >
                    {t('kit.remove')}
                  </button>
                </div>
              )}
            </li>
          );
        })}
        {suggestions.map((suggestion, offset) => {
          const index = criterion.questions.length + offset;
          const number = String(index + 1);
          return (
            <li key={suggestion.id} className="kit-item kit-suggestion" aria-busy={working === suggestion.id || undefined}>
              <p className="kit-question-text">
                <EngineSuggestionPill /> {suggestion.question}
              </p>
              <p className="kit-listen">{t('kit.listenFor', { text: suggestion.listenFor })}</p>
              {canEdit && (
                <div role="group" aria-label={t('kit.rowActions', { number, criterion: criterion.text })} className="kit-actions">
                  <button
                    type="button"
                    className="button-primary button-inline kit-small"
                    aria-label={t('kit.acceptLabel', { number, criterion: criterion.text })}
                    aria-disabled={busy || undefined}
                    aria-busy={working === suggestion.id || undefined}
                    onClick={() => !busy && onAccept(suggestion, index)}
                  >
                    {t('kit.accept')}
                  </button>
                  <button
                    type="button"
                    className="button-secondary kit-small"
                    aria-label={t('kit.editLabel', { number, criterion: criterion.text })}
                    aria-disabled={busy || undefined}
                    onClick={() => !busy && onEdit(suggestion)}
                  >
                    {t('kit.edit')}
                  </button>
                  <button
                    type="button"
                    className="button-secondary kit-small"
                    aria-label={t('kit.dismissLabel', { number, criterion: criterion.text })}
                    aria-disabled={busy || undefined}
                    onClick={() => !busy && onDismiss(suggestion, index)}
                  >
                    {t('kit.dismiss')}
                  </button>
                </div>
              )}
            </li>
          );
        })}
      </ol>
    </div>
  );
}

/** The Scorecards section: one line per submitted scorecard, opening it read-only; Record or Replace my scorecard. */
function Scorecards({ view, headingId, interviewDay }: { view: InterviewKitView; headingId: string; interviewDay: (date: string) => string }) {
  const { t } = useTranslation();
  const recordable = !view.archived && !view.retentionEnded && view.criteria.length > 0;
  return (
    <section className="kit-scorecards" aria-labelledby={headingId}>
      <h4 id={headingId} className="kit-scorecards-title">
        {t('scorecard.section')}
      </h4>
      {view.scorecards.length === 0 ? (
        <p className="kit-scorecards-empty">{t('scorecard.none')}</p>
      ) : (
        <ul className="kit-scorecard-list">
          {view.scorecards.map((card) => (
            <li key={card.id}>
              <Link to={scorecardPath(view.applicationId, card.id)}>
                {[
                  card.author,
                  t('scorecard.interviewed', { date: interviewDay(card.interviewDate) }),
                  t('scorecard.countMet', { number: String(card.met) }),
                  t('scorecard.countNotMet', { number: String(card.notMet) }),
                  t('scorecard.countStillUnclear', { number: String(card.stillUnclear) }),
                  t('scorecard.countNotCovered', { number: String(card.notCovered) }),
                ].join(' · ')}
              </Link>
            </li>
          ))}
        </ul>
      )}
      {recordable && (
        <Link to={scorecardFormPath(view.applicationId)} className="button-secondary kit-record">
          {view.myScorecardId ? t('scorecard.replaceMine') : t('scorecard.record')}
        </Link>
      )}
    </section>
  );
}
