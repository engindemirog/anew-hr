import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { WebhookDeliveryBadge, WebhookStatusBadge } from './webhookBadges';
import { webhookDeliveriesUrl, type WebhookDelivery, type WebhookDeliveriesView } from './webhooksApi';

type PageState = { kind: 'loading' } | { kind: 'loaded'; view: WebhookDeliveriesView } | { kind: 'error' } | { kind: 'forbidden' } | { kind: 'not-found' };

/**
 * Spec 0024, AC-7, AC-10: one endpoint's delivery log — its name, address and status, then its newest 100 deliveries:
 * event (type and id), when it happened, status (with the next attempt while pending), attempts and the last outcome
 * with its time. Message contents are never kept, so never shown.
 */
export function WebhookDeliveriesPage() {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const { id = '' } = useParams();
  const [state, setState] = useState<PageState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let current = true;
    api
      .request<WebhookDeliveriesView>(webhookDeliveriesUrl(id))
      .then((view) => {
        if (current) setState({ kind: 'loaded', view });
      })
      .catch((error: unknown) => {
        if (!current) return;
        if (error instanceof ApiError && error.status === 403) setState({ kind: 'forbidden' });
        else if (error instanceof ApiError && error.status === 404) setState({ kind: 'not-found' });
        else setState({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, id, attempt]);

  const at = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));
  const outcome = (delivery: WebhookDelivery) => {
    if (!delivery.lastOutcome) return null;
    if (delivery.lastStatusCode !== null && delivery.lastOutcome !== 'TimedOut') return t('webhooks.log.statusCode', { code: delivery.lastStatusCode });
    return t(`webhooks.outcome.${delivery.lastOutcome}`);
  };
  const view = state.kind === 'loaded' ? state.view : undefined;

  return (
    <section aria-labelledby="webhook-deliveries-heading" className="page webhook-deliveries-page">
      <p className="back-link">
        <Link to="/webhooks">{t('webhooks.log.back')}</Link>
      </p>
      <div className="page-heading-row">
        <h2 id="webhook-deliveries-heading">{t('webhooks.log.heading')}</h2>
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('webhooks.log.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('webhooks.log.error')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('webhooks.noPermission')}</p>}
        {state.kind === 'not-found' && <p className="state-card">{t('webhooks.log.notFound')}</p>}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            setAttempt((value) => value + 1);
          }}
        >
          {t('webhooks.retry')}
        </button>
      )}
      {view && (
        <section className="card details-card webhook-log-endpoint" aria-labelledby="webhook-log-endpoint-heading">
          <h3 id="webhook-log-endpoint-heading" className="card-title details-card-title webhook-name">
            {view.endpoint.name}
          </h3>
          <p className="webhook-address">{view.endpoint.address}</p>
          <WebhookStatusBadge status={view.endpoint.status} />
        </section>
      )}
      {view && view.deliveries.length === 0 && <p className="state-card webhook-log-empty">{t('webhooks.log.empty')}</p>}
      {view && view.deliveries.length > 0 && (
        <div className="card table-card">
          <div className="table-scroll" role="region" aria-label={t('webhooks.log.caption', { name: view.endpoint.name, count: view.deliveries.length })} tabIndex={0}>
            <table className="users-table webhook-log-table">
              <caption>{t('webhooks.log.caption', { name: view.endpoint.name, count: view.deliveries.length })}</caption>
              <thead>
                <tr>
                  <th scope="col">{t('webhooks.log.column.event')}</th>
                  <th scope="col">{t('webhooks.log.column.happened')}</th>
                  <th scope="col">{t('webhooks.log.column.status')}</th>
                  <th scope="col">{t('webhooks.log.column.attempts')}</th>
                  <th scope="col">{t('webhooks.log.column.lastOutcome')}</th>
                </tr>
              </thead>
              <tbody>
                {view.deliveries.map((delivery) => (
                  <tr key={delivery.id} data-status={delivery.status}>
                    <td>
                      <span className="webhook-event-type">{t(`webhooks.event.${delivery.eventType}`)}</span>
                      <span className="webhook-event-id">{delivery.eventId}</span>
                    </td>
                    <td>{at(delivery.occurredAt)}</td>
                    <td>
                      <WebhookDeliveryBadge status={delivery.status} />
                      {delivery.status === 'Pending' && delivery.nextAttemptAt && (
                        <span className="webhook-who">{t('webhooks.log.nextAttempt', { time: at(delivery.nextAttemptAt) })}</span>
                      )}
                    </td>
                    <td>{delivery.attempts}</td>
                    <td>
                      {outcome(delivery) ?? t('webhooks.none')}
                      {delivery.lastAttemptAt && <span className="webhook-who">{at(delivery.lastAttemptAt)}</span>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
      {view && <p className="field-hint webhook-log-note">{t('webhooks.log.note')}</p>}
    </section>
  );
}
