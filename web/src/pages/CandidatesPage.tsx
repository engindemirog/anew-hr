import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { PlusIcon } from '../shell/icons';
import { CANDIDATES_URL, formatDate, type CandidateListItem } from './candidateApi';
import { ConsentBadge, RetentionEndedBadge } from './candidateBadges';
import { BusinessId } from './positionBadges';

type CandidatesState = { kind: 'loading' } | { kind: 'loaded'; candidates: CandidateListItem[] } | { kind: 'error' } | { kind: 'forbidden' };

/**
 * Recruiting → Candidates (spec 0010, Requirement 4): the organization's candidates, newest first, for HR
 * only (the server refuses everyone else: the no-permission state). Drawn as the Positions table card,
 * New candidate top right.
 */
export function CandidatesPage({ organizationName }: { organizationName: string }) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const [state, setState] = useState<CandidatesState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let current = true;
    api
      .request<{ candidates: CandidateListItem[] }>(CANDIDATES_URL)
      .then((body) => {
        if (current) setState({ kind: 'loaded', candidates: body.candidates });
      })
      .catch((error: unknown) => {
        if (current) setState(error instanceof ApiError && error.status === 403 ? { kind: 'forbidden' } : { kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, attempt]);

  const caption = t('candidates.caption', { organization: organizationName });
  return (
    <section aria-labelledby="candidates-heading" className="page candidates-page">
      <div className="page-heading-row">
        <h2 id="candidates-heading">{t('candidates.heading')}</h2>
        {state.kind === 'loaded' && (
          <Link to="/candidates/new" className="button-primary button-with-icon">
            <PlusIcon />
            {t('candidates.new')}
          </Link>
        )}
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('candidates.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('candidates.error')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('candidates.noPermission')}</p>}
        {state.kind === 'loaded' && state.candidates.length === 0 && <p className="state-card state-card-tinted">{t('candidates.empty')}</p>}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            setAttempt((value) => value + 1);
          }}
        >
          {t('candidates.retry')}
        </button>
      )}
      {state.kind === 'loaded' && state.candidates.length > 0 && (
        <div className="card table-card">
          {/* Wider than a narrow screen: it scrolls sideways inside the card, by keyboard too (spec 0005, M-1). */}
          <div className="table-scroll" role="region" aria-label={caption} tabIndex={0}>
            <table className="candidates-table">
              <caption>{caption}</caption>
              <thead>
                <tr>
                  <th scope="col">{t('candidates.businessId')}</th>
                  <th scope="col">{t('candidates.fullName')}</th>
                  <th scope="col">{t('candidates.source')}</th>
                  <th scope="col">{t('candidates.consent')}</th>
                  <th scope="col">{t('candidates.retentionEnd')}</th>
                </tr>
              </thead>
              <tbody>
                {state.candidates.map((candidate) => (
                  <tr key={candidate.id}>
                    <td>
                      <BusinessId value={candidate.businessId} />
                    </td>
                    <td className="candidate-name-cell">
                      {/* A name is plain text in a text node: markup shows as written (AC-10). */}
                      <Link to={`/candidates/${candidate.id}`}>{candidate.fullName}</Link>
                    </td>
                    <td className="candidate-text-cell">{t(`candidateSource.${candidate.source}`)}</td>
                    <td>
                      <ConsentBadge status={candidate.consentStatus} />
                    </td>
                    <td>
                      {/* A flex line inside the cell, not on it: a flex <td> leaves the table's rows and lines (M-1). */}
                      <div className="candidate-retention-cell">
                        <span>{formatDate(candidate.retentionEndsOn, i18n.language)}</span>
                        {candidate.retentionEnded && <RetentionEndedBadge />}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </section>
  );
}
