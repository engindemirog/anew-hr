import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth, type Role } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { SetupLinkPanel } from './SetupLinkPanel';
import { RoleBadge, ROLES, SecondFactorBadge, StatusBadge, USERS_URL, type IssuedSetupLink, type UserStatus } from './userBadges';

interface UserDetails {
  id: string;
  fullName: string;
  email: string;
  role: Role;
  status: UserStatus;
  isSelf: boolean;
  secondFactorOn: boolean;
  secondFactorRequired: boolean;
}

type DetailsState =
  | { kind: 'loading' }
  | { kind: 'loaded'; user: UserDetails }
  | { kind: 'error' }
  | { kind: 'not-found' }
  | { kind: 'forbidden' };

type Change = { kind: 'role'; role: Role } | { kind: 'deactivate' } | { kind: 'reactivate' } | { kind: 'resetSecondFactor' };

/** Where each change is sent (spec 0005; spec 0007 for the second-factor reset). */
const CHANGE_PATHS: Record<Exclude<Change['kind'], 'role'>, string> = {
  deactivate: 'deactivate',
  reactivate: 'reactivate',
  resetSecondFactor: 'second-factor/reset',
};

/** Answers of a refused change the screen explains (spec 0005, Requirement 7). */
const REFUSALS: Record<string, string> = {
  'users.last-administrator': 'userDetails.refused.lastAdministrator',
  'users.self-change': 'userDetails.refused.selfChange',
  'users.deactivated': 'userDetails.refused.changed',
  'users.not-deactivated': 'userDetails.refused.changed',
  'users.not-invited': 'userDetails.refused.changed',
  'second-factor.off': 'userDetails.refused.secondFactorOff',
};

/**
 * Users → User details (spec 0005): role, deactivate or reactivate, a new setup link; spec 0007: the
 * second-factor state and its reset. Each change is confirmed.
 */
export function UserDetailsPage() {
  const { t } = useTranslation();
  const { api } = useAuth();
  const { id = '' } = useParams();
  const roleId = useId();
  const [state, setState] = useState<DetailsState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [selectedRole, setSelectedRole] = useState<Role>();
  const [confirming, setConfirming] = useState<Change>();
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ kind: 'done' | 'refused' | 'error'; text: string; at: number }>();
  const [issued, setIssued] = useState<IssuedSetupLink>();
  const alertRef = useRef<HTMLParagraphElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  // After a status change the button that opened the confirmation is gone: focus goes to the heading
  // once the reloaded details are shown, not to the page body (review round 1, L-4).
  const focusHeading = useRef(false);

  useEffect(() => {
    let current = true;
    api
      .request<UserDetails>(`${USERS_URL}/${encodeURIComponent(id)}`)
      .then((user) => {
        if (!current) return;
        setState({ kind: 'loaded', user });
        setSelectedRole(user.role);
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
    if (message && message.kind !== 'done') alertRef.current?.focus();
  }, [message]);

  useEffect(() => {
    if (state.kind === 'loaded' && focusHeading.current) {
      focusHeading.current = false;
      headingRef.current?.focus();
    }
  }, [state]);

  const reload = () => setAttempt((value) => value + 1);

  function refused(error: unknown) {
    const code = error instanceof ApiError ? error.code : undefined;
    const key = code ? REFUSALS[code] : undefined;
    setMessage(key ? { kind: 'refused', text: t(key), at: Date.now() } : { kind: 'error', text: t('userDetails.serverError'), at: Date.now() });
    if (code === 'not-found') setState({ kind: 'not-found' });
    else if (key) reload();
  }

  async function apply(change: Change, user: UserDetails) {
    setSaving(true);
    try {
      if (change.kind === 'role') {
        await api.request(`${USERS_URL}/${user.id}/role`, { method: 'PUT', body: { role: change.role } });
      } else {
        await api.request(`${USERS_URL}/${user.id}/${CHANGE_PATHS[change.kind]}`, { method: 'POST' });
      }
      setMessage({ kind: 'done', text: t(`userDetails.done.${change.kind}`, { name: user.fullName }), at: Date.now() });
      focusHeading.current = change.kind !== 'role';
      reload();
    } catch (error) {
      refused(error);
    } finally {
      setSaving(false);
      setConfirming(undefined);
    }
  }

  async function issueLink(user: UserDetails) {
    setSaving(true);
    try {
      setIssued(await api.request<IssuedSetupLink>(`${USERS_URL}/${user.id}/setup-link`, { method: 'POST' }));
      setMessage(undefined);
    } catch (error) {
      refused(error);
    } finally {
      setSaving(false);
    }
  }

  const heading = state.kind === 'loaded' ? state.user.fullName : t('userDetails.heading');
  return (
    <section aria-labelledby="user-details-heading" className="page user-details-page">
      <p className="back-link">
        <Link to="/users">{t('userDetails.back')}</Link>
      </p>
      <h2 id="user-details-heading" tabIndex={-1} ref={headingRef}>
        {heading}
      </h2>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('userDetails.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('userDetails.error')}</p>}
        {state.kind === 'not-found' && <p className="state-card state-card-tinted">{t('userDetails.notFound')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('users.noPermission')}</p>}
        {message?.kind === 'done' && <p className="form-message form-message-info">{message.text}</p>}
      </div>
      {message && message.kind !== 'done' && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={message.at}>
          {message.text}
        </p>
      )}
      {state.kind === 'error' && (
        <button type="button" onClick={() => { setState({ kind: 'loading' }); reload(); }}>
          {t('users.retry')}
        </button>
      )}
      {state.kind === 'loaded' && (
        <div className="card details-card" aria-busy={saving}>
          <dl className="details-list">
            <div>
              <dt>{t('users.email')}</dt>
              <dd>{state.user.email}</dd>
            </div>
            <div>
              <dt>{t('users.role')}</dt>
              <dd>
                <RoleBadge role={state.user.role} />
              </dd>
            </div>
            <div>
              <dt>{t('users.status')}</dt>
              <dd>
                <StatusBadge status={state.user.status} />
              </dd>
            </div>
            <div>
              <dt>{t('userDetails.secondFactor.label')}</dt>
              <dd>
                <SecondFactorBadge on={state.user.secondFactorOn} />
              </dd>
            </div>
          </dl>
          {state.user.isSelf ? (
            <p className="details-note">{t('userDetails.self')}</p>
          ) : (
            <div className="details-actions">
              {state.user.status !== 'Deactivated' && (
                <div className="form-field role-change">
                  <label htmlFor={roleId}>{t('userDetails.newRole')}</label>
                  <div className="inline-controls">
                    <select id={roleId} value={selectedRole} onChange={(event) => setSelectedRole(event.target.value as Role)}>
                      {ROLES.map((role) => (
                        <option key={role} value={role}>
                          {t(`roles.${role}`)}
                        </option>
                      ))}
                    </select>
                    <button
                      type="button"
                      className="button-secondary"
                      disabled={saving || !selectedRole || selectedRole === state.user.role}
                      onClick={() => selectedRole && setConfirming({ kind: 'role', role: selectedRole })}
                    >
                      {t('userDetails.changeRole')}
                    </button>
                  </div>
                </div>
              )}
              <div className="inline-controls">
                {state.user.status === 'Invited' && (
                  <button type="button" className="button-secondary" disabled={saving} onClick={() => void issueLink(state.user)}>
                    {t('userDetails.newLink')}
                  </button>
                )}
                {state.user.status === 'Deactivated' ? (
                  <button type="button" className="button-secondary" disabled={saving} onClick={() => setConfirming({ kind: 'reactivate' })}>
                    {t('userDetails.reactivate')}
                  </button>
                ) : (
                  <button type="button" className="button-danger" disabled={saving} onClick={() => setConfirming({ kind: 'deactivate' })}>
                    {t('userDetails.deactivate')}
                  </button>
                )}
                {state.user.secondFactorOn && (
                  <button type="button" className="button-danger" disabled={saving} onClick={() => setConfirming({ kind: 'resetSecondFactor' })}>
                    {t('userDetails.resetSecondFactor')}
                  </button>
                )}
              </div>
            </div>
          )}
        </div>
      )}
      {confirming && state.kind === 'loaded' && (
        <Dialog title={t(`userDetails.confirm.${confirming.kind}.title`)} onClose={() => setConfirming(undefined)} busy={saving}>
          <p>
            {t(`userDetails.confirm.${confirming.kind}.${confirming.kind === 'resetSecondFactor' && !state.user.secondFactorRequired ? 'bodyOptional' : 'body'}`, {
              name: state.user.fullName,
              role: confirming.kind === 'role' ? t(`roles.${confirming.role}`) : '',
            })}
          </p>
          <div className="dialog-actions">
            <button type="button" className="button-secondary" disabled={saving} onClick={() => setConfirming(undefined)}>
              {t('dialog.cancel')}
            </button>
            <button
              type="button"
              className={confirming.kind === 'deactivate' || confirming.kind === 'resetSecondFactor' ? 'button-danger-solid' : 'button-primary'}
              disabled={saving}
              aria-busy={saving || undefined}
              data-autofocus
              onClick={() => void apply(confirming, state.user)}
            >
              {saving ? t('userDetails.saving') : t(`userDetails.confirm.${confirming.kind}.confirm`)}
            </button>
          </div>
        </Dialog>
      )}
      {issued && state.kind === 'loaded' && (
        <Dialog title={t('setupLink.heading')} onClose={() => setIssued(undefined)}>
          <SetupLinkPanel issued={issued} fullName={state.user.fullName} onDone={() => setIssued(undefined)} />
        </Dialog>
      )}
    </section>
  );
}
