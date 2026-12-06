import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { AssessAgainDialog } from './AssessAgainDialog';
import { CriterionTypeBadge } from './criterionBadges';
import { useModelName } from './engineBadges';
import { HumanVerdictDialog } from './HumanVerdictDialog';
import { kitGroupId } from './kitApi';
import type { MatchAssessmentDetails, MatchAssessmentState, MatchAssessmentView, MatchRow } from './matchApi';
import { VerdictPill } from './verdictBadges';

interface CriteriaMatchCardProps {
  match: MatchAssessmentState;
  /** HR asks the engine and records human verdicts; a Hiring Manager reads (spec 0016, Requirement 8). */
  canAssess: boolean;
  /** Spec 0018: how many kit questions each criterion has; an Uncertain row with some links to its group in the kit card. */
  kitQuestions?: Record<string, number>;
}

/**
 * Application → Criteria match (spec 0016), drawn as brief Screen 1's criteria–evidence card: the violet "7/9" head on
 * the light violet band and its sentence — a summary, never a single score — then one row per criterion with the
 * bold criterion, its type and the verdict pill on the left, the quoted passages with their source and the engine's
 * explanation on the right, and a person's verdict beside the engine's. HR asks for an assessment, asks again after a
 * confirmation, and records human verdicts; the request's result, the engine being unavailable and every refusal are
 * announced.
 */
export function CriteriaMatchCard({ match, canAssess, kitQuestions = {} }: CriteriaMatchCardProps) {
  const { t, i18n } = useTranslation();
  const modelName = useModelName();
  const headingId = useId();
  const hintId = useId();
  const { load, assessing, outcome } = match;
  const [confirming, setConfirming] = useState(false);
  const [recording, setRecording] = useState<MatchRow>();
  const [announcement, setAnnouncement] = useState<{ text: string; at: number }>();
  const headingRef = useRef<HTMLHeadingElement>(null);
  const focusHeading = useRef(false);

  // The not-assessed button leaves once an assessment is shown; focus then goes to the heading, never the page body.
  useEffect(() => {
    if (outcome?.kind === 'done' && (!document.activeElement || document.activeElement === document.body)) headingRef.current?.focus();
  }, [outcome]);

  useEffect(() => {
    if (focusHeading.current && load.kind !== 'loading' && !recording) {
      focusHeading.current = false;
      headingRef.current?.focus();
    }
  });

  const view: MatchAssessmentView | undefined = load.kind === 'loaded' ? load.view : undefined;
  const assessment = view?.assessment ?? null;
  const unavailable = view?.unavailable ?? null;
  const failed = outcome && outcome.kind !== 'done' ? outcome : undefined;
  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  const blocked = assessing || unavailable !== null;
  const result = outcome?.kind === 'done' && assessment?.summary ? t('match.result', { met: String(assessment.summary.met), total: String(assessment.summary.total) }) : undefined;

  function reload() {
    focusHeading.current = true;
    match.reload();
  }

  const assessButton = (again: boolean) => (
    <button
      type="button"
      className={`${again ? 'button-secondary' : 'button-primary'} match-assess`}
      aria-disabled={blocked || undefined}
      aria-busy={assessing || undefined}
      aria-describedby={hintId}
      onClick={() => {
        if (blocked) return;
        if (again) setConfirming(true);
        else void match.assess();
      }}
    >
      {assessing ? t('match.running') : again ? t('match.again') : t('match.assess')}
    </button>
  );

  return (
    <>
      <div role="status" aria-live="polite" className="visually-hidden">
        {assessing && <span>{t('match.running')}</span>}
        {result && <span key={`result-${outcome?.at}`}>{result}</span>}
        {announcement && <span key={`saved-${announcement.at}`}>{announcement.text}</span>}
      </div>
      <section className="card match-card" aria-labelledby={headingId} aria-busy={assessing || undefined}>
        <div className="match-card-header">
          <h3 id={headingId} tabIndex={-1} ref={headingRef} className="card-title">
            {t('match.heading')}
          </h3>
        </div>
        {failed && (
          <div className="match-message form-message-row">
            <p role="alert" className="form-message form-message-error" key={failed.at}>
              {failed.kind === 'unavailable'
                ? t(`match.unavailable.${failed.reason}`)
                : failed.kind === 'refused'
                  ? t(`match.refused.${failed.code}`)
                  : t('match.assessError')}
            </p>
            {failed.kind === 'refused' && failed.code !== 'Running' && (
              <button type="button" className="button-secondary" onClick={reload}>
                {t('match.reload')}
              </button>
            )}
          </div>
        )}
        {load.kind === 'loading' && <p className="match-line">{t('match.loading')}</p>}
        {load.kind === 'error' && (
          <div className="match-message form-message-row">
            <p className="form-message form-message-error">{t('match.loadError')}</p>
            <button type="button" className="button-secondary" onClick={match.retry}>
              {t('match.retry')}
            </button>
          </div>
        )}
        {view && !assessment && (
          <div className="match-empty">
            <p className="match-line">{t('match.notAssessed')}</p>
            {canAssess && (
              <div className="match-ask">
                {assessButton(false)}
                <p id={hintId} className="field-hint match-hint">
                  {unavailable ? t(`match.reason.${unavailable}`) : t('match.paidCall')}
                </p>
              </div>
            )}
          </div>
        )}
        {assessment && (
          <Assessment
            assessment={assessment}
            canRecord={canAssess && assessment.evidence === 'Present' && unavailable !== 'RetentionEnded'}
            kitQuestions={kitQuestions}
            onRecord={setRecording}
          />
        )}
        {assessment && (
          <div className="match-footer">
            <p className="match-meta">
              {t('match.madeBy', { model: modelName(assessment.model), version: assessment.engineVersion, date: day(assessment.assessedAt), name: assessment.assessedBy })}
            </p>
            {canAssess && (
              <div className="match-ask">
                {assessButton(true)}
                <p id={hintId} className="field-hint match-hint">
                  {unavailable ? t(`match.reason.${unavailable}`) : t('match.paidCall')}
                </p>
              </div>
            )}
          </div>
        )}
        <p className="match-notice">{t('match.notice')}</p>
      </section>
      {confirming && (
        <AssessAgainDialog
          onCancel={() => setConfirming(false)}
          onConfirm={() => {
            setConfirming(false);
            void match.assess();
          }}
        />
      )}
      {recording && assessment && (
        <HumanVerdictDialog
          assessmentId={assessment.id}
          row={recording}
          onClose={() => setRecording(undefined)}
          onDone={(saved) => {
            match.show(saved);
            setAnnouncement((previous) => ({ text: t('match.saved', { criterion: recording.criterionText }), at: (previous?.at ?? 0) + 1 }));
            setRecording(undefined);
          }}
          onReload={() => {
            setRecording(undefined);
            reload();
          }}
        />
      )}
    </>
  );
}

/** The assessment itself: the summary band, the evidence notice, the rows. */
function Assessment({
  assessment,
  canRecord,
  kitQuestions,
  onRecord,
}: {
  assessment: MatchAssessmentDetails;
  canRecord: boolean;
  kitQuestions: Record<string, number>;
  onRecord: (row: MatchRow) => void;
}) {
  const { t, i18n } = useTranslation();
  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  const summary = assessment.summary;
  return (
    <>
      {summary && (
        <div className="match-summary">
          <p className="match-score">
            <span className="match-score-figure">{t('match.score', { met: String(summary.met), total: String(summary.total) })}</span>
            <span className="match-score-text">{t('match.scoreText')}</span>
          </p>
          <p className="match-counts">
            {[summary.uncertain > 0 ? t('match.uncertainCount', { count: summary.uncertain }) : '', summary.byPerson > 0 ? t('match.byPerson', { count: summary.byPerson }) : '']
              .filter(Boolean)
              .join(' · ')}
          </p>
        </div>
      )}
      {assessment.earlierEngineVersion && <p className="match-line match-earlier">{t('match.earlierVersion', { version: assessment.engineVersion })}</p>}
      {assessment.evidence !== 'Present' && <p className="match-line match-evidence-gone">{t(`match.evidence.${assessment.evidence}`)}</p>}
      {assessment.rows.length > 0 && (
        <ol className="match-rows">
          {assessment.rows.map((row) => (
            <li key={row.criterionId} className="match-row" aria-label={row.criterionText}>
              <div className="match-row-criterion">
                {/* The criterion as written; the engine's words below in text nodes, shown as written, never interpreted. */}
                <span className="match-criterion-text">{row.criterionText}</span>
                <span className="match-row-badges">
                  <CriterionTypeBadge type={row.criterionType} /> <VerdictPill verdict={row.verdict} />
                </span>
              </div>
              <div className="match-row-evidence">
                {row.passages.map((passage, index) => (
                  <blockquote key={index} className="match-passage">
                    <p>{t('match.quoted', { text: passage.text })}</p>
                    <footer className="match-source">{passage.page === null ? t('match.sourceCv') : t('match.sourcePage', { page: String(passage.page) })}</footer>
                  </blockquote>
                ))}
                <p className="match-explanation">{row.explanation}</p>
                {row.passageNotFound && <p className="match-not-found">{t('match.passageNotFound')}</p>}
                {(row.humanVerdict?.verdict ?? row.verdict) === 'Uncertain' && (kitQuestions[row.criterionId] ?? 0) > 0 && (
                  <a
                    href={`#${kitGroupId(row.criterionId)}`}
                    className="match-kit-link"
                    onClick={(event) => {
                      event.preventDefault();
                      document.getElementById(kitGroupId(row.criterionId))?.querySelector<HTMLElement>('.kit-group-heading')?.focus();
                    }}
                  >
                    {t('kit.matchLink', { count: kitQuestions[row.criterionId] })}
                  </a>
                )}
                {row.humanVerdict && (
                  <p className="match-human">
                    <span className="match-human-label">{t('match.humanLabel')}</span> <VerdictPill verdict={row.humanVerdict.verdict} />{' '}
                    <span className="match-human-note">{t('match.humanLine', { note: row.humanVerdict.note, name: row.humanVerdict.actorName, date: day(row.humanVerdict.at) })}</span>
                  </p>
                )}
                {canRecord && (
                  <button type="button" className="button-secondary match-record" aria-label={t('match.recordLabel', { criterion: row.criterionText })} onClick={() => onRecord(row)}>
                    {t('match.record')}
                  </button>
                )}
              </div>
            </li>
          ))}
        </ol>
      )}
    </>
  );
}
