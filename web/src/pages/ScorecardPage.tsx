import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useLocation, useNavigate } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { shiftDate, utcToday } from './candidateApi';
import { CriterionTypeBadge } from './criterionBadges';
import { FindingBadge } from './findingBadges';
import {
  FINDINGS,
  INTERVIEW_DAYS_BACK,
  kitApi,
  NOTE_MAX,
  NOTE_MIN,
  needsNote,
  textLength,
  type Finding,
  type InterviewKitView,
  type KitCriterion,
  type ScorecardView,
} from './kitApi';
import { MaskedScreeningBadge } from './pipelineBadges';
import { FROM_SUMMARY, summaryPath } from './summaryApi';
import { VerdictPill } from './verdictBadges';

type Load<T> = { kind: 'loading' } | { kind: 'loaded'; value: T } | { kind: 'error' } | { kind: 'not-found' } | { kind: 'forbidden' };

function loadState<T>(error: unknown): Load<T> {
  if (error instanceof ApiError && error.status === 404) return { kind: 'not-found' };
  if (error instanceof ApiError && error.status === 403) return { kind: 'forbidden' };
  return { kind: 'error' };
}

/** A date as the interview date is written (yyyy-mm-dd), shown in the reader's language. */
export function useInterviewDay() {
  const { i18n } = useTranslation();
  return (date: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(`${date}T00:00:00Z`));
}

/**
 * The Interview scorecard screen (spec 0018, Requirement 7), at its own address under the application: the masked
 * heading, the reminder line, the interview date, and one block per criterion in order — the criterion, its type, the
 * matrix verdict as context, the kit questions with their listen-for lines, the finding and the note. Submitting a second
 * time replaces one's own scorecard after a confirmation; the earlier one stays on record. With a scorecard id it shows
 * that scorecard read-only.
 */
export function ScorecardPage({ applicationId, scorecardId }: { applicationId: string; scorecardId?: string }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [kit, setKit] = useState<Load<InterviewKitView>>({ kind: 'loading' });
  const [card, setCard] = useState<Load<ScorecardView>>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let current = true;
    kitApi
      .get(api, applicationId)
      .then((value) => current && setKit({ kind: 'loaded', value }))
      .catch((error: unknown) => current && setKit(loadState(error)));
    return () => {
      current = false;
    };
  }, [api, applicationId, attempt]);

  useEffect(() => {
    if (!scorecardId) return;
    let current = true;
    kitApi
      .getScorecard(api, scorecardId)
      .then((value) => current && setCard({ kind: 'loaded', value }))
      .catch((error: unknown) => current && setCard(loadState(error)));
    return () => {
      current = false;
    };
  }, [api, scorecardId, attempt]);

  // The read-only view needs the scorecard; the kit only adds its questions and verdicts as context.
  const state: Load<unknown> = scorecardId ? card : kit;
  const businessId = scorecardId ? (card.kind === 'loaded' ? card.value.candidateBusinessId : undefined) : kit.kind === 'loaded' ? kit.value.candidateBusinessId : undefined;
  const view = kit.kind === 'loaded' ? kit.value : undefined;
  // Spec 0019 (plan amendment A-7): a scorecard opened from the Candidate summary returns there.
  const location = useLocation();
  const fromSummary = (location.state as typeof FROM_SUMMARY | null)?.from === FROM_SUMMARY.from;

  return (
    <section aria-labelledby="scorecard-heading" className="page scorecard-page">
      <p className="back-link">
        {fromSummary ? (
          <Link to={summaryPath(applicationId)}>{t('summary.backFromScorecard')}</Link>
        ) : (
          <Link to={`/applications/${encodeURIComponent(applicationId)}`}>{t('scorecard.back')}</Link>
        )}
      </p>
      <div className="application-heading-line">
        <h2 id="scorecard-heading" tabIndex={-1} className="position-heading">
          {businessId ? t('scorecard.title', { businessId }) : t('scorecard.heading')}
        </h2>
        {businessId && (
          <span className="application-badges">
            <MaskedScreeningBadge />
          </span>
        )}
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('scorecard.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('scorecard.loadError')}</p>}
        {state.kind === 'not-found' && <p className="state-card state-card-tinted">{t('scorecard.notFound')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('scorecard.noPermission')}</p>}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          className="application-retry"
          onClick={() => {
            setKit({ kind: 'loading' });
            setCard({ kind: 'loading' });
            setAttempt((value) => value + 1);
          }}
        >
          {t('scorecard.retry')}
        </button>
      )}
      {scorecardId && card.kind === 'loaded' && <ReadOnlyScorecard card={card.value} kit={view} />}
      {!scorecardId && view && <ScorecardForm view={view} onReload={() => setAttempt((value) => value + 1)} />}
    </section>
  );
}

/** A submitted scorecard: the same blocks without inputs. */
function ReadOnlyScorecard({ card, kit }: { card: ScorecardView; kit: InterviewKitView | undefined }) {
  const { t, i18n } = useTranslation();
  const interviewDay = useInterviewDay();
  const when = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));
  const context = new Map((kit?.criteria ?? []).map((c) => [c.criterionId, c]));
  return (
    <div className="card scorecard-card">
      <p className="scorecard-meta">
        {t('scorecard.readMeta', { name: card.author, date: interviewDay(card.interviewDate), submitted: when(card.submittedAt) })}
      </p>
      <ol className="scorecard-blocks">
        {card.blocks.map((block) => {
          const criterion = context.get(block.criterionId);
          return (
            <li key={block.criterionId} className="scorecard-block scorecard-body" aria-label={block.criterionText}>
              <BlockContext text={block.criterionText} type={block.criterionType} criterion={criterion} />
              <div className="scorecard-inputs">
                <p className="scorecard-finding">
                  <span className="scorecard-label">{t('scorecard.findingLabel')}</span> <FindingBadge finding={block.finding} />
                </p>
                <p className="scorecard-note">{block.note ? t('scorecard.noteValue', { note: block.note }) : t('scorecard.noNote')}</p>
              </div>
            </li>
          );
        })}
      </ol>
    </div>
  );
}

/** The left side of a block: the criterion, its type, the verdict as context, the kit questions with their listen-for lines. */
function BlockContext({ text, type, criterion, titled = true }: { text: string; type: KitCriterion['type']; criterion: KitCriterion | undefined; titled?: boolean }) {
  const { t } = useTranslation();
  return (
    <div className="scorecard-context">
      {titled && <p className="match-criterion-text">{text}</p>}
      <span className="match-row-badges">
        <CriterionTypeBadge type={type} /> {criterion?.verdict && <VerdictPill verdict={criterion.verdict} />}
      </span>
      {criterion && criterion.questions.length > 0 && (
        <ol className="scorecard-questions" aria-label={t('scorecard.questions', { criterion: text })}>
          {criterion.questions.map((question) => (
            <li key={question.id}>
              <p className="kit-question-text">{question.question}</p>
              {question.listenFor && <p className="kit-listen">{t('kit.listenFor', { text: question.listenFor })}</p>}
            </li>
          ))}
        </ol>
      )}
    </div>
  );
}

type Values = Record<string, { finding: Finding; note: string }>;
type Errors = { date?: string; findings: Record<string, { finding?: string; note?: string }> };
type Refusal = 'archived' | 'retentionEnded' | 'changed' | 'serverError';

const REFUSALS: Record<string, Refusal> = {
  'kit.archived': 'archived',
  'kit.retention-ended': 'retentionEnded',
  'kit.changed': 'changed',
  'not-found': 'changed',
};

const FINDING_KEY = /^findings\[(\d+)\]\.(\w+)$/i;

function ScorecardForm({ view, onReload }: { view: InterviewKitView; onReload: () => void }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const navigate = useNavigate();
  const interviewDay = useInterviewDay();
  const formId = useId();
  // Today and the earliest interview date in the UTC calendar, as the server checks them, read once when the form opens.
  const [{ today, earliest }] = useState(() => {
    const now = utcToday();
    return { today: now, earliest: shiftDate(now, { days: -INTERVIEW_DAYS_BACK }) };
  });
  const [date, setDate] = useState(today);
  // Every criterion starts at Not covered (spec 0018, Interview scorecard): the interviewer changes only what the interview covered.
  const [values, setValues] = useState<Values>(() => Object.fromEntries(view.criteria.map((c) => [c.criterionId, { finding: 'NotCovered', note: '' }])));
  const [errors, setErrors] = useState<Errors & { at: number }>();
  const [refusal, setRefusal] = useState<{ kind: Refusal; at: number }>();
  const [confirming, setConfirming] = useState(false);
  const [saving, setSaving] = useState(false);
  const inFlight = useRef(false);
  const summaryRef = useRef<HTMLDivElement>(null);
  const alertRef = useRef<HTMLParagraphElement>(null);
  const mine = view.scorecards.find((s) => s.id === view.myScorecardId);
  const fieldId = (criterionId: string, part: 'finding' | 'note') => `${formId}-${criterionId}-${part}`;
  const dateId = `${formId}-date`;

  useEffect(() => {
    if (errors) summaryRef.current?.focus();
  }, [errors]);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  if (view.retentionEnded) return <p className="state-card state-card-tinted">{t('kit.retentionEnded')}</p>;
  if (view.archived) return <p className="state-card state-card-tinted">{t('scorecard.archived')}</p>;

  async function send() {
    if (inFlight.current) return;
    inFlight.current = true;
    setSaving(true);
    const criteria = view.criteria;
    try {
      await kitApi.submitScorecard(api, view.applicationId, {
        interviewDate: date,
        replaces: view.myScorecardId,
        findings: criteria.map((c) => ({ criterionId: c.criterionId, finding: values[c.criterionId].finding, note: values[c.criterionId].note })),
      });
      navigate(`/applications/${encodeURIComponent(view.applicationId)}`, { state: { scorecardSubmitted: true } });
    } catch (error) {
      const at = Date.now();
      const fieldErrors = error instanceof ApiError ? error.errors : {};
      const found: Errors = { findings: {} };
      let any = false;
      for (const [key, codes] of Object.entries(fieldErrors)) {
        const code = codes[0];
        if (key === 'interviewDate') {
          found.date = t('scorecard.dateError', { days: String(INTERVIEW_DAYS_BACK) });
          any = true;
          continue;
        }
        const match = FINDING_KEY.exec(key);
        const criterion = match ? criteria[Number(match[1])] : undefined;
        if (!match || !criterion) continue;
        const entry = (found.findings[criterion.criterionId] ??= {});
        if (match[2].toLowerCase() === 'finding') entry.finding = t('scorecard.findingRequired');
        else if (code === 'scorecard.note-required') entry.note = t('scorecard.noteRequired');
        else entry.note = needsNote(values[criterion.criterionId].finding) ? t('scorecard.noteLength', { min: String(NOTE_MIN), max: String(NOTE_MAX) }) : t('scorecard.noteMax', { max: String(NOTE_MAX) });
        any = true;
      }
      if (any) {
        setRefusal(undefined);
        setErrors({ ...found, at });
      } else {
        const code = error instanceof ApiError ? error.code : undefined;
        const kind = code && fieldErrors.findings ? 'changed' : (code && REFUSALS[code]) || 'serverError';
        setErrors(undefined);
        setRefusal({ kind, at });
      }
      inFlight.current = false;
      setSaving(false);
    }
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    if (inFlight.current) return;
    if (view.myScorecardId) setConfirming(true);
    else void send();
  }

  const update = (criterionId: string, change: Partial<Values[string]>, clear: 'finding' | 'note') => {
    setValues((previous) => ({ ...previous, [criterionId]: { ...previous[criterionId], ...change } }));
    setErrors((previous) => {
      if (!previous?.findings[criterionId]?.[clear]) return previous;
      return { ...previous, findings: { ...previous.findings, [criterionId]: { ...previous.findings[criterionId], [clear]: undefined } } };
    });
  };

  const summary = errors
    ? [
        ...(errors.date ? [{ id: dateId, text: t('scorecard.summaryItem', { field: t('scorecard.date'), error: errors.date }) }] : []),
        ...view.criteria.flatMap((c) => {
          const entry = errors.findings[c.criterionId];
          return [
            entry?.finding ? { id: `${fieldId(c.criterionId, 'finding')}-0`, text: t('scorecard.summaryItem', { field: c.text, error: entry.finding }) } : null,
            entry?.note ? { id: fieldId(c.criterionId, 'note'), text: t('scorecard.summaryItem', { field: c.text, error: entry.note }) } : null,
          ].filter((item): item is { id: string; text: string } => item !== null);
        }),
      ]
    : [];
  const settled = refusal !== undefined && refusal.kind !== 'serverError';

  return (
    <form noValidate className="card scorecard-card scorecard-form" onSubmit={submit} aria-busy={saving || undefined}>
      <p className="scorecard-reminder">{t('scorecard.reminder')}</p>
      {summary.length > 0 && (
        <div role="alert" tabIndex={-1} ref={summaryRef} className="form-message form-message-error scorecard-summary" key={errors?.at}>
          <p>{t('scorecard.summary')}</p>
          <ul>
            {summary.map((item) => (
              <li key={item.id}>
                <a
                  href={`#${item.id}`}
                  onClick={(event) => {
                    event.preventDefault();
                    document.getElementById(item.id)?.focus();
                  }}
                >
                  {item.text}
                </a>
              </li>
            ))}
          </ul>
        </div>
      )}
      {refusal && (
        <div className="form-message-row scorecard-refusal">
          <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
            {t(`scorecard.refused.${refusal.kind}`)}
          </p>
          {refusal.kind === 'changed' && (
            <button type="button" className="button-secondary" onClick={onReload}>
              {t('kit.reload')}
            </button>
          )}
        </div>
      )}
      <div className="form-field scorecard-date">
        <label htmlFor={dateId}>{t('scorecard.date')}</label>
        <input
          id={dateId}
          type="date"
          name="interviewDate"
          value={date}
          min={earliest}
          max={today}
          aria-invalid={errors?.date ? true : undefined}
          aria-describedby={[`${dateId}-hint`, errors?.date ? `${dateId}-error` : null].filter(Boolean).join(' ')}
          onChange={(event) => {
            setDate(event.target.value);
            setErrors((previous) => (previous?.date ? { ...previous, date: undefined } : previous));
          }}
        />
        <p id={`${dateId}-hint`} className="field-hint">
          {t('scorecard.dateHint', { days: String(INTERVIEW_DAYS_BACK) })}
        </p>
        {errors?.date && (
          <p id={`${dateId}-error`} className="field-error">
            {errors.date}
          </p>
        )}
      </div>
      <ol className="scorecard-blocks">
        {view.criteria.map((criterion) => {
          const value = values[criterion.criterionId];
          const entry = errors?.findings[criterion.criterionId];
          const findingId = fieldId(criterion.criterionId, 'finding');
          const noteId = fieldId(criterion.criterionId, 'note');
          return (
            <li key={criterion.criterionId} className="scorecard-block">
              <fieldset className="scorecard-fieldset">
                <legend className="match-criterion-text scorecard-legend">{criterion.text}</legend>
                <div className="scorecard-body">
                  <BlockContext text={criterion.text} type={criterion.type} criterion={criterion} titled={false} />
                  <div className="scorecard-inputs">
                    <div
                      role="radiogroup"
                      aria-labelledby={`${findingId}-label`}
                      aria-describedby={entry?.finding ? `${findingId}-error` : undefined}
                      aria-invalid={entry?.finding ? true : undefined}
                      className="choice-field scorecard-findings"
                    >
                      <p id={`${findingId}-label`} className="scorecard-label">
                        {t('scorecard.findingLabel')}
                      </p>
                      <div className="reason-options">
                        {FINDINGS.map((finding, index) => (
                          <label key={finding} className="radio-option">
                            <input
                              id={`${findingId}-${index}`}
                              type="radio"
                              name={`finding-${criterion.criterionId}`}
                              value={finding}
                              checked={value.finding === finding}
                              onChange={() => update(criterion.criterionId, { finding }, 'finding')}
                            />
                            {t(`scorecard.finding.${finding}`)}
                          </label>
                        ))}
                      </div>
                      {entry?.finding && (
                        <p id={`${findingId}-error`} className="field-error">
                          {entry.finding}
                        </p>
                      )}
                    </div>
                    <div className="form-field">
                      <label htmlFor={noteId}>{t('scorecard.note')}</label>
                      <textarea
                        id={noteId}
                        rows={3}
                        value={value.note}
                        aria-invalid={entry?.note ? true : undefined}
                        aria-describedby={[`${noteId}-hint`, `${noteId}-counter`, entry?.note ? `${noteId}-error` : null].filter(Boolean).join(' ')}
                        onChange={(event) => update(criterion.criterionId, { note: event.target.value }, 'note')}
                      />
                      <p id={`${noteId}-hint`} className="field-hint">
                        {t('scorecard.noteHint', { min: String(NOTE_MIN), max: String(NOTE_MAX) })}
                      </p>
                      <p id={`${noteId}-counter`} className="field-hint rationale-counter" aria-live="polite">
                        {t('decisionDialog.counter', { count: String(textLength(value.note)), max: String(NOTE_MAX) })}
                      </p>
                      {entry?.note && (
                        <p id={`${noteId}-error`} className="field-error">
                          {entry.note}
                        </p>
                      )}
                    </div>
                  </div>
                </div>
              </fieldset>
            </li>
          );
        })}
      </ol>
      <div className="form-actions scorecard-actions">
        <Link to={`/applications/${encodeURIComponent(view.applicationId)}`} className="button-secondary">
          {t('dialog.cancel')}
        </Link>
        {!settled && (
          <button type="submit" className="button-primary button-inline" aria-disabled={saving || undefined} aria-busy={saving || undefined}>
            {saving ? t('scorecard.saving') : t('scorecard.submit')}
          </button>
        )}
      </div>
      {confirming && (
        <Dialog title={t('scorecard.replaceTitle', { date: mine ? interviewDay(mine.interviewDate) : '' })} onClose={() => setConfirming(false)}>
          <p className="replace-suggestions-body">{t('scorecard.replaceBody')}</p>
          <div className="dialog-actions">
            <button type="button" className="button-secondary" data-autofocus onClick={() => setConfirming(false)}>
              {t('dialog.cancel')}
            </button>
            <button
              type="button"
              className="button-primary"
              onClick={() => {
                setConfirming(false);
                void send();
              }}
            >
              {t('scorecard.replaceConfirm')}
            </button>
          </div>
        </Dialog>
      )}
    </form>
  );
}
