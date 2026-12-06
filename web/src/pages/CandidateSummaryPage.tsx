import { useEffect, useId, useState, type MouseEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { LockIcon } from '../shell/icons';
import { StageBadge } from './candidateBadges';
import { CriterionTypeBadge } from './criterionBadges';
import { scorecardPath } from './kitApi';
import { ArchivedBadge, MaskedScreeningBadge } from './pipelineBadges';
import { PositionStatusBadge } from './positionBadges';
import { useInterviewDay } from './ScorecardPage';
import { blockId, FROM_SUMMARY, summaryApi, type CandidateSummary, type SummaryBlock, type SummaryGlance } from './summaryApi';
import { SummaryCriterionBlock } from './SummaryCriterionBlock';

type SummaryLoad = { kind: 'loading' } | { kind: 'loaded'; summary: CandidateSummary } | { kind: 'error' } | { kind: 'not-found' } | { kind: 'forbidden' };

/** The application's **Candidate summary** (spec 0019), keyed by the application so a switch starts afresh (Known traps). */
export function CandidateSummaryPage() {
  const { id = '' } = useParams();
  return <Summary key={id} applicationId={id} />;
}

/** Moves focus to a criterion block's heading: the target of the at-a-glance counts and the two lists. */
function jumpTo(event: MouseEvent<HTMLAnchorElement>, criterionId: string) {
  event.preventDefault();
  document.getElementById(blockId(criterionId))?.querySelector<HTMLElement>('.summary-block-heading')?.focus();
}

/** Moves focus to a list's heading (the at-a-glance counts). */
function jumpToHeading(event: MouseEvent<HTMLAnchorElement>, headingId: string) {
  event.preventDefault();
  document.getElementById(headingId)?.focus();
}

/**
 * The Candidate summary screen (spec 0019, Sections): the masked head with its pills, the violet notice, *At a glance*,
 * *Still open* and *Findings differ*, one block per criterion (every *Must-have* first) and the *Interviews*. Composed by the
 * server from recorded evidence; nothing here moves, archives, decides or asks the engine — its only links lead to the
 * Application screen, its own blocks and the read-only scorecards.
 */
function Summary({ applicationId }: { applicationId: string }) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const [load, setLoad] = useState<SummaryLoad>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let current = true;
    summaryApi
      .get(api, applicationId)
      .then((summary) => {
        if (current) setLoad({ kind: 'loaded', summary });
      })
      .catch((error: unknown) => {
        if (!current) return;
        if (error instanceof ApiError && error.status === 404) setLoad({ kind: 'not-found' });
        else if (error instanceof ApiError && error.status === 403) setLoad({ kind: 'forbidden' });
        else setLoad({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, applicationId, attempt]);

  const summary = load.kind === 'loaded' ? load.summary : undefined;
  const moment = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));

  return (
    <section aria-labelledby="summary-heading" className="page summary-page">
      <p className="back-link">
        <Link to={`/applications/${encodeURIComponent(applicationId)}`}>{t('summary.back')}</Link>
      </p>
      <div className="application-heading-line">
        <h2 id="summary-heading" tabIndex={-1} className="position-heading">
          {summary ? t('summary.title', { businessId: summary.candidateBusinessId }) : t('summary.heading')}
        </h2>
        {summary && (
          <span className="application-badges">
            <MaskedScreeningBadge />
            {summary.archived ? <ArchivedBadge /> : <StageBadge stage={summary.stage} />}
            {summary.positionStatus !== 'Open' && <PositionStatusBadge status={summary.positionStatus} />}
          </span>
        )}
      </div>
      {summary && (
        <div className="summary-head-lines">
          <p className="summary-position">{t('summary.position', { businessId: summary.positionBusinessId, title: summary.positionTitle })}</p>
          <p className="summary-prepared">{t('summary.prepared', { date: moment(summary.preparedAt) })}</p>
        </div>
      )}
      <p className="comparison-notice summary-notice">
        <LockIcon />
        <span>{t('summary.notice')}</span>
      </p>
      <div role="status" aria-live="polite" className="page-status" data-state={load.kind}>
        {load.kind === 'loading' && <p className="state-card">{t('summary.loading')}</p>}
        {load.kind === 'error' && <p className="state-card state-card-error">{t('summary.error')}</p>}
        {load.kind === 'not-found' && <p className="state-card state-card-tinted">{t('summary.notFound')}</p>}
        {load.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('summary.noPermission')}</p>}
        {summary?.state === 'RetentionEnded' && <p className="state-card state-card-tinted">{t('summary.retentionEnded')}</p>}
      </div>
      {load.kind === 'error' && (
        <button
          type="button"
          className="button-secondary summary-retry"
          onClick={() => {
            setLoad({ kind: 'loading' });
            setAttempt((value) => value + 1);
          }}
        >
          {t('summary.retry')}
        </button>
      )}
      {summary?.state === 'Shown' && summary.glance && <Shown summary={summary} glance={summary.glance} />}
    </section>
  );
}

function Shown({ summary, glance }: { summary: CandidateSummary; glance: SummaryGlance }) {
  const { t } = useTranslation();
  const glanceId = useId();
  const openId = useId();
  const differId = useId();
  const criteriaId = useId();
  const interviewsId = useId();
  const interviewDay = useInterviewDay();
  const byId = new Map(summary.blocks.map((block) => [block.criterionId, block]));
  const open = summary.stillOpen.map((id) => byId.get(id)).filter((block): block is SummaryBlock => block !== undefined);
  const differ = summary.findingsDiffer.map((id) => byId.get(id)).filter((block): block is SummaryBlock => block !== undefined);
  const noCriteria = summary.blocks.length === 0;

  return (
    <>
      {noCriteria ? (
        <p className="state-card state-card-tinted summary-no-criteria">{t('summary.noCriteria')}</p>
      ) : (
        <>
          <section className="card summary-glance" aria-labelledby={glanceId}>
            <h3 id={glanceId} className="card-title">
              {t('summary.glance')}
            </h3>
            <AssessmentLine glance={glance} />
            <p className="summary-glance-line">
              {glance.interviews > 0 && glance.latestInterview
                ? t('summary.interviews', { count: glance.interviews, date: interviewDay(glance.latestInterview) })
                : t('summary.noInterview')}
            </p>
            {(open.length > 0 || differ.length > 0) && (
              <ul className="summary-counts">
                {open.length > 0 && (
                  <li>
                    <a href={`#${openId}`} onClick={(event) => jumpToHeading(event, openId)}>
                      {t('summary.openCount', { count: open.length })}
                    </a>
                  </li>
                )}
                {differ.length > 0 && (
                  <li>
                    <a href={`#${differId}`} onClick={(event) => jumpToHeading(event, differId)}>
                      {t('summary.differCount', { count: differ.length })}
                    </a>
                  </li>
                )}
              </ul>
            )}
          </section>
          {open.length > 0 && <CriterionList headingId={openId} title={t('summary.stillOpen')} blocks={open} />}
          {differ.length > 0 && <CriterionList headingId={differId} title={t('summary.findingsDiffer')} blocks={differ} />}
          {open.length === 0 && differ.length === 0 && glance.interviews > 0 && <p className="summary-nothing-open">{t('summary.nothingOpen')}</p>}
          <section className="summary-criteria" aria-labelledby={criteriaId}>
            <h3 id={criteriaId} className="summary-section-title">
              {t('summary.criteria')}
            </h3>
            {summary.blocks.map((block) => (
              <SummaryCriterionBlock key={block.criterionId} block={block} evidence={glance.evidence} businessId={summary.candidateBusinessId} />
            ))}
          </section>
        </>
      )}
      <section className="card summary-interviews" aria-labelledby={interviewsId}>
        <h3 id={interviewsId} className="card-title">
          {t('summary.interviewsHeading')}
        </h3>
        {summary.interviews.length === 0 ? (
          <p className="kit-scorecards-empty summary-interview-empty">{t('summary.noInterview')}</p>
        ) : (
          <ul className="kit-scorecard-list summary-interview-list">
            {summary.interviews.map((interview) => (
              <li key={interview.scorecardId}>
                <Link to={scorecardPath(summary.applicationId, interview.scorecardId)} state={FROM_SUMMARY}>
                  {[
                    interview.interviewer,
                    t('scorecard.interviewed', { date: interviewDay(interview.interviewDate) }),
                    t('scorecard.countMet', { number: String(interview.met) }),
                    t('scorecard.countNotMet', { number: String(interview.notMet) }),
                    t('scorecard.countStillUnclear', { number: String(interview.stillUnclear) }),
                    t('scorecard.countNotCovered', { number: String(interview.notCovered) }),
                  ].join(' · ')}
                </Link>
                {interview.beforeAssessment && <span className="summary-before">{t('summary.beforeAssessment')}</span>}
              </li>
            ))}
          </ul>
        )}
      </section>
    </>
  );
}

/** The assessment at a glance, as spec 0016's card writes it ("7/9 criteria met · 2 uncertain · 1 by a person"), or its state. */
function AssessmentLine({ glance }: { glance: SummaryGlance }) {
  const { t } = useTranslation();
  const summary = glance.evidence === 'Assessed' ? glance.assessment : null;
  return (
    <>
      {summary ? (
        <p className="summary-glance-line summary-assessment">
          <span className="match-score-figure">{t('match.score', { met: String(summary.met), total: String(summary.total) })}</span>{' '}
          <span>{t('summary.criteriaMet')}</span>
          {summary.uncertain > 0 && <span> · {t('match.uncertainCount', { count: summary.uncertain })}</span>}
          {summary.byPerson > 0 && <span> · {t('match.byPerson', { count: summary.byPerson })}</span>}
        </p>
      ) : (
        <p className="summary-glance-line">{t(`summary.evidence.${glance.evidence}`)}</p>
      )}
      {glance.earlierEngineVersion && glance.evidence !== 'NotAssessed' && <p className="summary-glance-line comparison-earlier">{t('summary.earlierVersion')}</p>}
    </>
  );
}

/** *Still open* or *Findings differ*: the criteria (text and type) in the blocks' order, each a jump link to its block. */
function CriterionList({ headingId, title, blocks }: { headingId: string; title: string; blocks: SummaryBlock[] }) {
  return (
    <section className="card summary-list" aria-labelledby={headingId}>
      <h3 id={headingId} tabIndex={-1} className="card-title">
        {title}
      </h3>
      <ul>
        {blocks.map((block) => (
          <li key={block.criterionId}>
            <a href={`#${blockId(block.criterionId)}`} onClick={(event) => jumpTo(event, block.criterionId)}>
              {block.text}
            </a>{' '}
            <CriterionTypeBadge type={block.type} />
          </li>
        ))}
      </ul>
    </section>
  );
}
