import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth, type Role } from '../auth/useAuth';
import { AddUserDialog } from './AddUserDialog';
import { RoleBadge, StatusBadge, USERS_URL, type UserStatus } from './userBadges';

export { USERS_URL } from './userBadges';

interface UserListItem {
  id: string;
  fullName: string;
  email: string;
  role: Role;
  status: UserStatus;
}

type UsersState = { kind: 'loading' } | { kind: 'loaded'; users: UserListItem[] } | { kind: 'error' } | { kind: 'forbidden' };

/**
 * Spec 0002, Requirement 5: the Administrator's list of their own organization's users. Spec 0005
 * adds each user's status, a link to their details, and Add user.
 */
export function UsersPage({ organizationName }: { organizationName: string }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [state, setState] = useState<UsersState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [adding, setAdding] = useState(false);
  const shown = useRef(false);

  useEffect(() => {
    let current = true;
    api
      .request<{ users: UserListItem[] }>(USERS_URL)
      .then((body) => {
        if (!current) return;
        shown.current = true;
        setState({ kind: 'loaded', users: body.users });
      })
      .catch((error: unknown) => {
        // A refresh after adding keeps the list on screen if it fails; the first load shows the state.
        if (!current || shown.current) return;
        setState(error instanceof ApiError && error.status === 403 ? { kind: 'forbidden' } : { kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, attempt]);

  return (
    <section aria-labelledby="users-heading" className="page users-page">
      <div className="page-heading-row">
        <h2 id="users-heading">{t('users.heading')}</h2>
        {state.kind === 'loaded' && (
          <button type="button" className="button-primary" onClick={() => setAdding(true)}>
            {t('users.add')}
          </button>
        )}
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('users.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('users.error')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('users.noPermission')}</p>}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            setAttempt((value) => value + 1);
          }}
        >
          {t('users.retry')}
        </button>
      )}
      {state.kind === 'loaded' && (
        <div className="card table-card">
          {/* Wider than a narrow screen: it scrolls sideways inside the card, by keyboard too (VERIFY round 1, M-1). */}
          <div className="table-scroll" role="region" aria-label={t('users.caption', { organization: organizationName })} tabIndex={0}>
            <table className="users-table">
              <caption>{t('users.caption', { organization: organizationName })}</caption>
              <thead>
                <tr>
                  <th scope="col">{t('users.name')}</th>
                  <th scope="col">{t('users.email')}</th>
                  <th scope="col">{t('users.role')}</th>
                  <th scope="col">{t('users.status')}</th>
                </tr>
              </thead>
              <tbody>
                {state.users.map((user) => (
                  <tr key={user.id}>
                    <td>
                      <Link to={`/users/${user.id}`}>{user.fullName}</Link>
                    </td>
                    <td>{user.email}</td>
                    <td>
                      <RoleBadge role={user.role} />
                    </td>
                    <td>
                      <StatusBadge status={user.status} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
      {adding && <AddUserDialog onClose={() => setAdding(false)} onAdded={() => setAttempt((value) => value + 1)} />}
    </section>
  );
}
