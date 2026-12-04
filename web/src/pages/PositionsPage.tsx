import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth, type Role } from '../auth/useAuth';
import { PlusIcon } from '../shell/icons';
import { BusinessId, managesPositions, PositionStatusBadge, POSITIONS_URL, type PositionListItem } from './positionBadges';

type PositionsState = { kind: 'loading' } | { kind: 'loaded'; positions: PositionListItem[] } | { kind: 'error' } | { kind: 'forbidden' };

/**
 * Recruiting → Positions (spec 0008, Requirement 4): the organization's positions, newest first, for HR;
 * a Hiring Manager gets the ones naming them (the server applies the row rule). The list is a table
 * card as Users (spec 0005), New position sits top right as "+ Yeni Pozisyon" in brief Screen 2.
 */
export function PositionsPage({ organizationName, role }: { organizationName: string; role: Role }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [state, setState] = useState<PositionsState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const canManage = managesPositions(role);

  useEffect(() => {
    let current = true;
    api
      .request<{ positions: PositionListItem[] }>(POSITIONS_URL)
      .then((body) => {
        if (current) setState({ kind: 'loaded', positions: body.positions });
      })
      .catch((error: unknown) => {
        if (current) setState(error instanceof ApiError && error.status === 403 ? { kind: 'forbidden' } : { kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, attempt]);

  const caption = t('positions.caption', { organization: organizationName });
  return (
    <section aria-labelledby="positions-heading" className="page positions-page">
      <div className="page-heading-row">
        <h2 id="positions-heading">{t('positions.heading')}</h2>
        {canManage && state.kind === 'loaded' && (
          <Link to="/positions/new" className="button-primary button-with-icon">
            <PlusIcon />
            {t('positions.new')}
          </Link>
        )}
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('positions.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('positions.error')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('positions.noPermission')}</p>}
        {state.kind === 'loaded' && state.positions.length === 0 && (
          <p className="state-card state-card-tinted">{t(canManage ? 'positions.empty' : 'positions.emptyHiringManager')}</p>
        )}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            setAttempt((value) => value + 1);
          }}
        >
          {t('positions.retry')}
        </button>
      )}
      {state.kind === 'loaded' && state.positions.length > 0 && (
        <div className="card table-card">
          {/* Wider than a narrow screen: it scrolls sideways inside the card, by keyboard too (spec 0005, M-1). */}
          <div className="table-scroll" role="region" aria-label={caption} tabIndex={0}>
            <table className="positions-table">
              <caption>{caption}</caption>
              <thead>
                <tr>
                  <th scope="col">{t('positions.businessId')}</th>
                  <th scope="col">{t('positions.title')}</th>
                  <th scope="col">{t('positions.unit')}</th>
                  <th scope="col">{t('positions.hiringManager')}</th>
                  <th scope="col">{t('positions.status')}</th>
                </tr>
              </thead>
              <tbody>
                {state.positions.map((position) => (
                  <tr key={position.id}>
                    <td>
                      <BusinessId value={position.businessId} />
                    </td>
                    <td className="position-title-cell">
                      <Link to={`/positions/${position.id}`}>{position.title}</Link>
                    </td>
                    <td className="position-text-cell">{position.unit}</td>
                    <td className={position.hiringManager ? 'position-text-cell' : 'position-text-cell cell-muted'}>{position.hiringManager?.fullName ?? t('positions.none')}</td>
                    <td>
                      <PositionStatusBadge status={position.status} />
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
