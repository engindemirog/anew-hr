import { useTranslation } from 'react-i18next';
import type { WebhookDeliveryStatus, WebhookEndpointStatus } from './webhooksApi';

/** An endpoint's status as the brief's pill: Active green, Disabled grey, Deleted red; the word is always shown. */
export function WebhookStatusBadge({ status }: { status: WebhookEndpointStatus }) {
  const { t } = useTranslation();
  return <span className={`status-badge webhook-status-${status}`}>{t(`webhooks.status.${status}`)}</span>;
}

/** A delivery's status: Delivered green, Pending violet, Failed red, Cancelled grey; the word is always shown. */
export function WebhookDeliveryBadge({ status }: { status: WebhookDeliveryStatus }) {
  const { t } = useTranslation();
  return <span className={`status-badge webhook-delivery-${status}`}>{t(`webhooks.delivery.${status}`)}</span>;
}
