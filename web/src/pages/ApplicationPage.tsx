import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useLocation, useParams } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth, type Role } from '../auth/useAuth';
import { RetentionEndedBadge, StageBadge } from './candidateBadges';
import { CriteriaMatchCard } from './CriteriaMatchCard';
import { DecisionDialog, type Decision } from './DecisionDialog';
import { HistoryCard } from './HistoryCard';
import { InterviewKitCard } from './InterviewKitCard';
import { useInterviewKit } from './kitApi';
import { useMatchAssessment } from './matchApi';
import { ArchivedBadge, MaskedScreeningBadge } from './pipelineBadges';
import { applicationUrl, nextStage, previousStage, type ApplicationDetails } from './pipelineApi';
import { managesPositions } from './positionBadges';
import { SuggestQuestionsButton } from './SuggestQuestionsButton';
import { summaryPath } from './summaryApi';

type ApplicationState = { kind: 'loading' } | { kind: 'loaded'; application: ApplicationDetails } | { kind: 'error' } | { kind: 'not-found' } | { kind: 'forbidden' };

/**
 * Recruiting → Pipeline → an application (spec 0011, Requirement 6), drawn as brief Screen 1: the masked heading with
 * its pills, the Criteria match card (spec 0016) above the History card, and on the right the Assessment information
 * card — with the engine version and date once assessed — and, for HR, the Human decision panel with the decisions the
 * current state allows. A Hiring Manager reads it all, with no decision and no engine request.
 */
export function ApplicationPage({ role }: { role: Role }) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const { id = '' } = useParams();
  const infoId = useId();
  const decisionId = useId();
  const [state, setState] = useState<ApplicationState>({ kind: 'loading' });
  const match = useMatchAssessment(api, id);
  const kit = useInterviewKit(api, id);
  // Spec 0018: back from a submitted scorecard, the screen says so once the application is shown.
  const location = useLocation();
  const [scorecardSubmitted] = useState(() => (location.state as { scorecardSubmitted?: boolean } | null)?.scorecardSubmitted === true);
  const seenMatch = useRef<unknown>(undefined);
  const [attempt, setAttempt] = useState(0);
  const [deciding, setDeciding] = useState<Decision>();
  const [done, setDone] = useState<string>();
  const headingRef = useRef<HTMLHeadingElement>(null);
  // After a decision the button that opened the dialog may be gone: focus goes to the heading once the new state
  // is shown, after the dialog has given focus back to its opener (Known traps: focus after unmount).
  const focusHeading = useRef(false);
  // After Reload the dialog gives focus back to its opener, which the reloaded state may no longer have: focus
  // then falls to the page body, so the heading takes it (VERIFY round 1, L-2).
  const reloadedFrom = useRef<ApplicationState | undefined>(undefined);

  useEffect(() => {
    let current = true;
    api
      .request<ApplicationDetails>(applicationUrl(id))
      .then((application) => {
        if (current) setState({ kind: 'loaded', application });
      })
      .catch((error: unknown) => {
        if (!current) return;
        if (error instanceof ApiError && error.status === 404) setState({ kind: 'not-found' });
        else if (error instanceof ApiError && error.status === 403) setState({ kind: 'forbidden' });
        else setState({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, id, attempt]);

  useEffect(() => {
    if (state.kind === 'loaded' && !deciding && focusHeading.current) {
      focusHeading.current = false;
      headingRef.current?.focus();
    }
    if (reloadedFrom.current && state !== reloadedFrom.current && state.kind !== 'loading' && !deciding) {
      reloadedFrom.current = undefined;
      if (!document.activeElement || document.activeElement === document.body) headingRef.current?.focus();
    }
  }, [state, deciding]);

  // A new assessment or a human verdict changes which criteria are Uncertain: the kit is read again (spec 0018).
  const { reload: reloadKit } = kit;
  useEffect(() => {
    if (match.load.kind !== 'loaded') return;
    if (seenMatch.current !== undefined && seenMatch.current !== match.load) reloadKit();
    seenMatch.current = match.load;
  }, [match.load, reloadKit]);

  const reload = () => setAttempt((value) => value + 1);
  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  const application = state.kind === 'loaded' ? state.application : undefined;
  const stageName = (stage: string) => t(`applicationStage.${stage}`);
  const assessed = match.load.kind === 'loaded' ? match.load.view.assessment : null;
  const kitQuestions = kit.load.kind === 'loaded' ? Object.fromEntries(kit.load.view.criteria.map((c) => [c.criterionId, c.questions.length])) : undefined;

  function decided(saved: ApplicationDetails, decision: Decision) {
    setDone(
      decision.kind === 'move'
        ? t('application.doneMoved', { stage: stageName(saved.stage) })
        : decision.kind === 'archive'
          ? t('application.doneArchived')
          : t('application.doneRestored', { stage: stageName(saved.stage) }),
    );
    focusHeading.current = true;
    setState({ kind: 'loaded', application: saved });
    setDeciding(undefined);
  }

  return (
    <section aria-labelledby="application-heading" className="page application-page">
      {application && (
        <p className="back-link">
          <Link to={`/positions/${encodeURIComponent(application.positionId)}/pipeline`}>{t('application.back')}</Link>
        </p>
      )}
      <div className="application-heading-line">
        <h2 id="application-heading" tabIndex={-1} ref={headingRef} className="position-heading">
          {application ? t('application.title', { businessId: application.candidateBusinessId }) : t('application.heading')}
        </h2>
        {application && (
          <span className="application-badges">
            <MaskedScreeningBadge />
            {application.archived ? <ArchivedBadge /> : <StageBadge stage={application.stage} />}
            {application.retentionEnded && <RetentionEndedBadge />}
          </span>
        )}
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('application.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('application.error')}</p>}
        {state.kind === 'not-found' && <p className="state-card state-card-tinted">{t('application.notFound')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('application.noPermission')}</p>}
        {done && <p className="form-message form-message-info">{done}</p>}
        {scorecardSubmitted && application && !done && <p className="form-message form-message-info">{t('scorecard.submitted')}</p>}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          className="application-retry"
          onClick={() => {
            setState({ kind: 'loading' });
            reload();
          }}
        >
          {t('application.retry')}
        </button>
      )}
      {application && (
        <div className="application-layout">
          <div className="application-main">
            <CriteriaMatchCard match={match} canAssess={managesPositions(role)} kitQuestions={kitQuestions} />
            <InterviewKitCard kit={kit} canEdit={managesPositions(role)} />
            <HistoryCard history={application.history} />
          </div>
          <div className="application-side">
            <section className="card" aria-labelledby={infoId}>
              <h3 id={infoId} className="card-title">
                {t('application.info')}
              </h3>
              <dl className="application-info">
                <div className="profile-item">
                  <dt>{t('application.position')}</dt>
                  <dd>{t('application.positionValue', { businessId: application.positionBusinessId, title: application.positionTitle })}</dd>
                </div>
                <div className="profile-item">
                  <dt>{t('application.maskState')}</dt>
                  <dd>{t('application.maskStateValue')}</dd>
                </div>
                <div className="profile-item">
                  <dt>{t('application.stage')}</dt>
                  <dd>{stageName(application.stage)}</dd>
                </div>
                <div className="profile-item">
                  <dt>{t('application.appliedOn')}</dt>
                  <dd>{day(application.appliedAt)}</dd>
                </div>
                <div className="profile-item">
                  <dt>{t('applicationEvidence.label')}</dt>
                  <dd>
                    {application.evidence === 'None' || !application.evidenceUploadedAt
                      ? t('applicationEvidence.None')
                      : t(`applicationEvidence.${application.evidence}`, { date: day(application.evidenceUploadedAt) })}
                  </dd>
                </div>
                {assessed && (
                  <div className="profile-item">
                    <dt>{t('match.infoVersion')}</dt>
                    <dd>{t('match.infoVersionValue', { version: assessed.engineVersion })}</dd>
                  </div>
                )}
                {assessed && (
                  <div className="profile-item">
                    <dt>{t('match.infoAssessed')}</dt>
                    <dd>{day(assessed.assessedAt)}</dd>
                  </div>
                )}
                {application.archived && application.archiveReason && (
                  <div className="profile-item">
                    <dt>{t('application.archiveReason')}</dt>
                    <dd>{t(`archiveReason.${application.archiveReason}`)}</dd>
                  </div>
                )}
              </dl>
            </section>
            {managesPositions(role) && <SuggestQuestionsButton kit={kit} />}
            {/* Spec 0019: every role that reaches this screen (HR and the position's Hiring Manager) reads the summary. */}
            <Link to={summaryPath(application.id)} className="button-secondary application-summary-link">
              {t('summary.open')}
            </Link>
            {managesPositions(role) && <DecisionPanel application={application} headingId={decisionId} onDecide={setDeciding} />}
          </div>
        </div>
      )}
      {deciding && application && (
        <DecisionDialog
          application={application}
          decision={deciding}
          onClose={() => setDeciding(undefined)}
          onDone={(saved) => decided(saved, deciding)}
          onReload={() => {
            reloadedFrom.current = state;
            setDone(undefined);
            setDeciding(undefined);
            reload();
          }}
        />
      )}
    </section>
  );
}

/**
 * The Human decision panel (brief Screen 1's "İnsan kararı bekleniyor"): the decisions the state allows — a step
 * forward (primary), a step back, Archive; Restore only when archived. Once the retention period has ended the
 * application can only be archived.
 */
function DecisionPanel({ application, headingId, onDecide }: { application: ApplicationDetails; headingId: string; onDecide: (decision: Decision) => void }) {
  const { t } = useTranslation();
  const forward = nextStage(application.stage);
  const back = previousStage(application.stage);
  const moves = !application.archived && !application.retentionEnded;
  return (
    <section className="decision-panel" aria-labelledby={headingId}>
      <div role="group" aria-label={t('application.actions')} className="decision-actions">
        {/* Keyed by stage: a move to another stage is another button, so focus never stays on one that changed meaning (VERIFY round 1, L-2). */}
        {moves && forward && (
          <button key={`forward-${forward}`} type="button" className="button-primary" onClick={() => onDecide({ kind: 'move', to: forward })}>
            {t('application.moveTo', { stage: t(`applicationStage.${forward}`) })}
          </button>
        )}
        {moves && back && (
          <button key={`back-${back}`} type="button" className="button-secondary" onClick={() => onDecide({ kind: 'move', to: back })}>
            {t('application.moveBack', { stage: t(`applicationStage.${back}`) })}
          </button>
        )}
        {!application.archived && (
          <button type="button" className="button-secondary" onClick={() => onDecide({ kind: 'archive' })}>
            {t('application.archive')}
          </button>
        )}
        {application.archived && !application.retentionEnded && (
          <button type="button" className="button-primary" onClick={() => onDecide({ kind: 'restore' })}>
            {t('application.restore')}
          </button>
        )}
      </div>
      {application.retentionEnded && <p className="decision-retention">{t('application.retentionEnded')}</p>}
      <div className="decision-note">
        <h3 id={headingId} className="decision-note-title">
          {t('application.decision')}
        </h3>
        <p>{t('application.decisionText')}</p>
      </div>
    </section>
  );
}
