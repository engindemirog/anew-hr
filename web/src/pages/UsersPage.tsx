import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth, type Role } from '../auth/useAuth';

export const USERS_URL = '/api/v1/users';

interface UserListItem {
  id: string;
  fullName: string;
  email: string;
  role: Role;
}

type UsersState = { kind: 'loading' } | { kind: 'loaded'; users: UserListItem[] } | { kind: 'error' } | { kind: 'forbidden' };

/** Spec 0002, Requirement 5: the Administrator's list of their own organization's users. */
export function UsersPage({ organizationName }: { organizationName: string }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [state, setState] = useState<UsersState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let current = true;
    api
      .request<{ users: UserListItem[] }>(USERS_URL)
      .then((body) => current && setState({ kind: 'loaded', users: body.users }))
      .catch((error: unknown) => {
        if (!current) return;
        setState(error instanceof ApiError && error.status === 403 ? { kind: 'forbidden' } : { kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, attempt]);

  return (
    <section aria-labelledby="users-heading" className="page users-page">
      <h2 id="users-heading">{t('users.heading')}</h2>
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
          <table className="users-table">
            <caption>{t('users.caption', { organization: organizationName })}</caption>
            <thead>
              <tr>
                <th scope="col">{t('users.name')}</th>
                <th scope="col">{t('users.email')}</th>
                <th scope="col">{t('users.role')}</th>
              </tr>
            </thead>
            <tbody>
              {state.users.map((user) => (
                <tr key={user.id}>
                  <td>{user.fullName}</td>
                  <td>{user.email}</td>
                  <td>
                    <span className={`role-badge role-badge-${user.role}`}>{t(`roles.${user.role}`)}</span>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
