import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { AddWebhookDialog } from './AddWebhookDialog';
import { WebhookDeliveryBadge, WebhookStatusBadge } from './webhookBadges';
import { notDeletedCount, WEBHOOKS_URL, type WebhookEndpoint, type WebhookEndpointsView } from './webhooksApi';
import { WebhookStatusDialog, type WebhookAction } from './WebhookStatusDialogs';

type PageState = { kind: 'loading' } | { kind: 'loaded'; view: WebhookEndpointsView } | { kind: 'error' } | { kind: 'forbidden' };
const DONE: Record<WebhookAction, string> = { disable: 'webhooks.disabled', enable: 'webhooks.enabled', delete: 'webhooks.deleted' };
type Open = { kind: 'add' } | { kind: WebhookAction; endpoint: WebhookEndpoint } | undefined;

/**
 * Spec 0024, AC-1, AC-8, AC-10: the organization's webhook endpoints. An intro card with Add endpoint, then the endpoints
 * table of spec 0023's keys screen — the address without its query string, never the secret — with Deliveries for every
 * endpoint and Disable or Enable, and Delete, for one not deleted.
 */
export function WebhooksPage({ organizationName }: { organizationName: string }) {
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
      .request<WebhookEndpointsView>(WEBHOOKS_URL)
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

  // After a status dialog, its opener may leave with the row's actions (deleted): focus goes to the page heading.
  useEffect(() => {
    if (focusHeading > 0) headingRef.current?.focus();
  }, [focusHeading]);

  const reload = () => setAttempt((value) => value + 1);
  const announce = (text: string) => setMessage((previous) => ({ text, at: (previous?.at ?? 0) + 1 }));
  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  const time = (iso: string) => new Intl.DateTimeFormat(i18n.language, { timeStyle: 'short' }).format(new Date(iso));

  const view = state.kind === 'loaded' ? state.view : undefined;
  const full = view !== undefined && notDeletedCount(view) >= view.maxEndpoints;
  const finished = (text: string) => {
    setOpen(undefined);
    announce(text);
    setFocusHeading((value) => value + 1);
    reload();
  };

  return (
    <section aria-labelledby="webhooks-heading" className="page webhooks-page">
      <div className="page-heading-row">
        <h2 id="webhooks-heading" tabIndex={-1} ref={headingRef}>
          {t('webhooks.heading')}
        </h2>
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('webhooks.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('webhooks.error')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('webhooks.noPermission')}</p>}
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
          {t('webhooks.retry')}
        </button>
      )}
      {view && (
        <section className="card details-card webhooks-intro" aria-labelledby="webhooks-intro-heading">
          <h3 id="webhooks-intro-heading" className="card-title details-card-title">
            {t('webhooks.introHeading')}
          </h3>
          <p>{t('webhooks.intro')}</p>
          <div className="details-actions">
            {/* At the cap the button stays focusable (focus can return to it from a dialog) but does nothing. */}
            <button
              type="button"
              className="button-primary"
              aria-disabled={full || undefined}
              aria-describedby={full ? limitId : undefined}
              onClick={() => {
                if (!full) setOpen({ kind: 'add' });
              }}
            >
              {t('webhooks.add')}
            </button>
            {full && (
              <p id={limitId} className="field-hint webhooks-limit">
                {t('webhooks.limit', { max: view.maxEndpoints })}
              </p>
            )}
          </div>
        </section>
      )}
      {view && view.endpoints.length === 0 && <p className="state-card webhooks-empty">{t('webhooks.empty')}</p>}
      {view && view.endpoints.length > 0 && (
        <div className="card table-card">
          <div className="table-scroll" role="region" aria-label={t('webhooks.caption', { organization: organizationName })} tabIndex={0}>
            <table className="users-table webhooks-table">
              <caption>{t('webhooks.caption', { organization: organizationName })}</caption>
              <thead>
                <tr>
                  <th scope="col">{t('webhooks.column.name')}</th>
                  <th scope="col">{t('webhooks.column.address')}</th>
                  <th scope="col">{t('webhooks.column.events')}</th>
                  <th scope="col">{t('webhooks.column.created')}</th>
                  <th scope="col">{t('webhooks.column.lastDelivery')}</th>
                  <th scope="col">{t('webhooks.column.status')}</th>
                  <th scope="col">{t('webhooks.column.actions')}</th>
                </tr>
              </thead>
              <tbody>
                {view.endpoints.map((endpoint) => (
                  <tr key={endpoint.id} data-status={endpoint.status}>
                    <td className="webhook-name">{endpoint.name}</td>
                    <td>
                      <span className="webhook-address">{endpoint.address}</span>
                    </td>
                    <td>
                      <ul className="webhook-events">
                        {endpoint.events.map((event) => (
                          <li key={event}>{t(`webhooks.event.${event}`)}</li>
                        ))}
                      </ul>
                    </td>
                    <td>
                      <span className="webhook-when">{day(endpoint.createdAt)}</span>
                      <span className="webhook-who">{t('webhooks.createdBy', { name: endpoint.createdByName })}</span>
                    </td>
                    <td>
                      {endpoint.lastDeliveryAt && endpoint.lastDeliveryStatus ? (
                        <>
                          <span className="webhook-when">{day(endpoint.lastDeliveryAt)}</span>
                          <span className="webhook-when">{time(endpoint.lastDeliveryAt)}</span>
                          <WebhookDeliveryBadge status={endpoint.lastDeliveryStatus} />
                        </>
                      ) : (
                        t('webhooks.none')
                      )}
                    </td>
                    <td>
                      <WebhookStatusBadge status={endpoint.status} />
                      {endpoint.status !== 'Active' && endpoint.statusChangedAt && endpoint.statusChangedByName && (
                        <span className="webhook-who">{t('webhooks.changedBy', { name: endpoint.statusChangedByName, date: day(endpoint.statusChangedAt) })}</span>
                      )}
                    </td>
                    <td>
                      <div className="webhook-actions">
                        <Link to={`/webhooks/${endpoint.id}/deliveries`} aria-label={t('webhooks.deliveriesLabel', { name: endpoint.name })}>
                          {t('webhooks.deliveries')}
                        </Link>
                        {endpoint.status === 'Active' && (
                          <button type="button" className="button-secondary" aria-label={t('webhooks.disableLabel', { name: endpoint.name })} onClick={() => setOpen({ kind: 'disable', endpoint })}>
                            {t('webhooks.disable')}
                          </button>
                        )}
                        {endpoint.status === 'Disabled' && (
                          <button type="button" className="button-secondary" aria-label={t('webhooks.enableLabel', { name: endpoint.name })} onClick={() => setOpen({ kind: 'enable', endpoint })}>
                            {t('webhooks.enable')}
                          </button>
                        )}
                        {endpoint.status !== 'Deleted' && (
                          <button type="button" className="button-danger" aria-label={t('webhooks.deleteLabel', { name: endpoint.name })} onClick={() => setOpen({ kind: 'delete', endpoint })}>
                            {t('webhooks.delete')}
                          </button>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
      {view && open?.kind === 'add' && (
        <AddWebhookDialog
          maxEndpoints={view.maxEndpoints}
          onClose={() => setOpen(undefined)}
          onRegistered={(name) => {
            announce(t('webhooks.registered', { name }));
            reload();
          }}
          onReload={reload}
        />
      )}
      {open && open.kind !== 'add' && (
        <WebhookStatusDialog
          action={open.kind}
          endpoint={open.endpoint}
          onClose={() => setOpen(undefined)}
          onDone={() => finished(t(DONE[open.kind], { name: open.endpoint.name }))}
          onChangedMeanwhile={() => finished(t('webhooks.changedMeanwhile'))}
        />
      )}
    </section>
  );
}
