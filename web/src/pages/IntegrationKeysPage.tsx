import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { CreateIntegrationKeyDialog } from './CreateIntegrationKeyDialog';
import { IntegrationKeyStatusBadge } from './integrationKeyBadges';
import { activeCount, INTEGRATION_KEYS_URL, type IntegrationKey, type IntegrationKeysView } from './integrationKeysApi';
import { RevokeIntegrationKeyDialog } from './RevokeIntegrationKeyDialog';

type PageState = { kind: 'loading' } | { kind: 'loaded'; view: IntegrationKeysView } | { kind: 'error' } | { kind: 'forbidden' };
type Open = { kind: 'create' } | { kind: 'revoke'; key: IntegrationKey } | undefined;

/**
 * Spec 0023, AC-1, AC-2, AC-7, AC-10: the organization's integration keys. An intro card with Create key, then the keys
 * table of spec 0005's Users screen — the public identifier only, never the key — with Revoke for every active key.
 */
export function IntegrationKeysPage({ organizationName }: { organizationName: string }) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const limitId = useId();
  const [state, setState] = useState<PageState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [open, setOpen] = useState<Open>();
  const [message, setMessage] = useState<{ text: string; at: number }>();
  const shown = useRef(false);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const [focusHeading, setFocusHeading] = useState(0);

  useEffect(() => {
    let current = true;
    api
      .request<IntegrationKeysView>(INTEGRATION_KEYS_URL)
      .then((view) => {
        if (!current) return;
        shown.current = true;
        setState({ kind: 'loaded', view });
      })
      .catch((error: unknown) => {
        // A refresh after a change keeps the list on screen if it fails; the first load shows the state.
        if (!current || shown.current) return;
        setState(error instanceof ApiError && error.status === 403 ? { kind: 'forbidden' } : { kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, attempt]);

  // Fix round 1 (VERIFY F-4): after the revoke dialog has returned focus to its opener, that Revoke button leaves with
  // its row (revoked, or already revoked meanwhile); focus goes to the page heading instead of the body.
  useEffect(() => {
    if (focusHeading > 0) headingRef.current?.focus();
  }, [focusHeading]);

  const reload = () => setAttempt((value) => value + 1);
  const announce = (text: string) => setMessage((previous) => ({ text, at: (previous?.at ?? 0) + 1 }));
  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  const time = (iso: string) => new Intl.DateTimeFormat(i18n.language, { timeStyle: 'short' }).format(new Date(iso));

  const view = state.kind === 'loaded' ? state.view : undefined;
  const full = view !== undefined && activeCount(view) >= view.maxActive;

  return (
    <section aria-labelledby="integration-keys-heading" className="page integration-keys-page">
      <div className="page-heading-row">
        <h2 id="integration-keys-heading" tabIndex={-1} ref={headingRef}>
          {t('integrationKeys.heading')}
        </h2>
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('integrationKeys.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('integrationKeys.error')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('integrationKeys.noPermission')}</p>}
        {message && (
          <p className="form-message form-message-info" key={message.at}>
            {message.text}
          </p>
        )}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            reload();
          }}
        >
          {t('integrationKeys.retry')}
        </button>
      )}
      {view && (
        <section className="card details-card integration-keys-intro" aria-labelledby="integration-keys-intro-heading">
          <h3 id="integration-keys-intro-heading" className="card-title details-card-title">
            {t('integrationKeys.introHeading')}
          </h3>
          <p>{t('integrationKeys.intro')}</p>
          <div className="details-actions">
            {/* At the cap the button stays focusable (focus can return to it from a dialog) but does nothing. */}
            <button
              type="button"
              className="button-primary"
              aria-disabled={full || undefined}
              aria-describedby={full ? limitId : undefined}
              onClick={() => {
                if (!full) setOpen({ kind: 'create' });
              }}
            >
              {t('integrationKeys.create')}
            </button>
            {full && (
              <p id={limitId} className="field-hint integration-keys-limit">
                {t('integrationKeys.limit', { max: view.maxActive })}
              </p>
            )}
          </div>
        </section>
      )}
      {view && view.keys.length === 0 && <p className="state-card integration-keys-empty">{t('integrationKeys.empty')}</p>}
      {view && view.keys.length > 0 && (
        <div className="card table-card">
          <div className="table-scroll" role="region" aria-label={t('integrationKeys.caption', { organization: organizationName })} tabIndex={0}>
            <table className="users-table integration-keys-table">
              <caption>{t('integrationKeys.caption', { organization: organizationName })}</caption>
              <thead>
                <tr>
                  <th scope="col">{t('integrationKeys.column.name')}</th>
                  <th scope="col">{t('integrationKeys.column.key')}</th>
                  <th scope="col">{t('integrationKeys.column.permissions')}</th>
                  <th scope="col">{t('integrationKeys.column.created')}</th>
                  <th scope="col">{t('integrationKeys.column.expires')}</th>
                  <th scope="col">{t('integrationKeys.column.lastUsed')}</th>
                  <th scope="col">{t('integrationKeys.column.status')}</th>
                  <th scope="col">{t('integrationKeys.column.actions')}</th>
                </tr>
              </thead>
              <tbody>
                {view.keys.map((key) => (
                  <tr key={key.id} data-status={key.status}>
                    <td className="integration-key-name">{key.name}</td>
                    <td>
                      <span className="integration-key-public" aria-label={t('integrationKeys.keyLabel', { publicId: key.publicId })}>
                        {t('integrationKeys.keyPrefix', { publicId: key.publicId })}
                      </span>
                    </td>
                    <td>
                      <ul className="integration-key-permissions">
                        {key.permissions.map((permission) => (
                          <li key={permission}>{t(`integrationKeys.permission.${permission}`)}</li>
                        ))}
                      </ul>
                    </td>
                    <td>
                      <span className="integration-key-when">{day(key.createdAt)}</span>
                      <span className="integration-key-who">{t('integrationKeys.createdBy', { name: key.createdByName })}</span>
                    </td>
                    <td>{day(key.expiresAt)}</td>
                    <td>
                      {key.lastUsedAt ? (
                        <>
                          <span className="integration-key-when">{day(key.lastUsedAt)}</span>
                          <span className="integration-key-when">{time(key.lastUsedAt)}</span>
                        </>
                      ) : (
                        t('integrationKeys.never')
                      )}
                    </td>
                    <td>
                      <IntegrationKeyStatusBadge status={key.status} />
                      {key.status === 'Revoked' && key.revokedAt && key.revokedByName && (
                        <span className="integration-key-who">{t('integrationKeys.revokedBy', { name: key.revokedByName, date: day(key.revokedAt) })}</span>
                      )}
                    </td>
                    <td>
                      {key.status === 'Active' && (
                        <button
                          type="button"
                          className="button-danger"
                          aria-label={t('integrationKeys.revokeLabel', { name: key.name })}
                          onClick={() => setOpen({ kind: 'revoke', key })}
                        >
                          {t('integrationKeys.revoke')}
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
      {view && open?.kind === 'create' && (
        <CreateIntegrationKeyDialog
          maxActive={view.maxActive}
          onClose={() => setOpen(undefined)}
          onCreated={(name) => {
            announce(t('integrationKeys.created', { name }));
            reload();
          }}
          onReload={reload}
        />
      )}
      {open?.kind === 'revoke' && (
        <RevokeIntegrationKeyDialog
          integrationKey={open.key}
          onClose={() => setOpen(undefined)}
          onRevoked={() => {
            setOpen(undefined);
            announce(t('integrationKeys.revoked', { name: open.key.name }));
            setFocusHeading((value) => value + 1);
            reload();
          }}
          onAlreadyRevoked={() => {
            setOpen(undefined);
            announce(t('integrationKeys.alreadyRevoked'));
            setFocusHeading((value) => value + 1);
            reload();
          }}
        />
      )}
    </section>
  );
}
