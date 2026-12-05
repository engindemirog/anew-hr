import { useEffect, useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useAuth } from '../auth/useAuth';
import { positionApplicationsUrl, type MaskedApplication } from './candidateApi';
import { StageBadge } from './candidateBadges';
import type { PositionDetails } from './positionBadges';

type CardState = { kind: 'loading' } | { kind: 'loaded'; applications: MaskedApplication[] } | { kind: 'error' };

/**
 * Position details → Applications (spec 0010, Requirement 7), drawn as brief Screen 2's masked cards: the
 * candidate's `#A-NNNN`, "[Masked profile]", the stage pill and the applied date, with the violet notice
 * strip. The server answers no name or contact data for any role. Spec 0011: each card opens its Application
 * screen, and the header links to the position's pipeline.
 */
export function ApplicationsCard({ position }: { position: PositionDetails }) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const headingId = useId();
  const [state, setState] = useState<CardState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const draft = position.status === 'Draft';

  useEffect(() => {
    if (draft) return;
    let current = true;
    api
      .request<{ applications: MaskedApplication[] }>(positionApplicationsUrl(position.id))
      .then((body) => {
        if (current) setState({ kind: 'loaded', applications: body.applications });
      })
      .catch(() => {
        if (current) setState({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, position.id, draft, attempt]);

  const applications = !draft && state.kind === 'loaded' ? state.applications : [];
  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  return (
    <section className="card applications-card" aria-labelledby={headingId}>
      <div className="criteria-card-header">
        <h3 id={headingId} className="card-title criteria-card-title">
          {t('applications.heading')}
          {applications.length > 0 && (
            <>
              {' · '}
              <span className="criteria-counts">{t('applications.count', { count: String(applications.length) })}</span>
            </>
          )}
        </h3>
        <span className="applications-card-tools">
          {applications.length > 0 && <span className="status-badge masked-badge">{t('applications.masked')}</span>}
          {/* Spec 0011: the position's pipeline, where its applications are decided. */}
          {!draft && (
            <Link to={`/positions/${encodeURIComponent(position.id)}/pipeline`} className="applications-open-pipeline">
              {t('pipeline.openFromCard')}
            </Link>
          )}
        </span>
      </div>
      <div role="status" aria-live="polite" className="applications-status">
        {draft && <p className="criteria-empty">{t('applications.draft')}</p>}
        {!draft && state.kind === 'loading' && <p className="criteria-empty">{t('applications.loading')}</p>}
        {!draft && state.kind === 'error' && <p className="criteria-empty state-card-error">{t('applications.error')}</p>}
        {!draft && state.kind === 'loaded' && applications.length === 0 && <p className="criteria-empty">{t('applications.empty')}</p>}
      </div>
      {!draft && state.kind === 'error' && (
        <p className="applications-retry">
          <button
            type="button"
            className="button-secondary"
            onClick={() => {
              setState({ kind: 'loading' });
              setAttempt((value) => value + 1);
            }}
          >
            {t('applications.retry')}
          </button>
        </p>
      )}
      {applications.length > 0 && (
        <ul className="masked-card-list">
          {applications.map((application) => (
            <li key={application.id}>
              {/* Spec 0011: each card opens its Application screen. */}
              <Link
                to={`/applications/${encodeURIComponent(application.id)}`}
                className="masked-card masked-card-link"
                aria-label={t('pipeline.cardName', { businessId: application.candidateBusinessId, stage: t(`applicationStage.${application.stage}`) })}
              >
                <span className="masked-id">#{application.candidateBusinessId}</span>
                <strong className="masked-profile">{t('applications.maskedProfile')}</strong>
                <span className="masked-card-footer">
                  <StageBadge stage={application.stage} />
                  <span className="masked-applied">{t('applications.applied', { date: day(application.appliedAt) })}</span>
                </span>
              </Link>
            </li>
          ))}
        </ul>
      )}
      {!draft && state.kind === 'loaded' && <p className="masked-notice">{t('applications.notice')}</p>}
    </section>
  );
}
