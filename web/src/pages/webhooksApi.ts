import { ApiError } from '../auth/apiClient';

/** Spec 0024: the organization's webhook endpoints and their delivery logs (Administrators only). */
export const WEBHOOKS_URL = '/api/v1/webhooks';
export const webhookActionUrl = (id: string, action: 'disable' | 'enable' | 'delete') => `${WEBHOOKS_URL}/${id}/${action}`;
export const webhookDeliveriesUrl = (id: string) => `${WEBHOOKS_URL}/${id}/deliveries`;

export type WebhookEventType = 'ApplicationCreated' | 'ApplicationStageChanged';
export const WEBHOOK_EVENTS: WebhookEventType[] = ['ApplicationCreated', 'ApplicationStageChanged'];

export type WebhookEndpointStatus = 'Active' | 'Disabled' | 'Deleted';
export type WebhookDeliveryStatus = 'Pending' | 'Delivered' | 'Failed' | 'Cancelled';
export type WebhookOutcome =
  | 'Delivered'
  | 'HttpStatus'
  | 'TimedOut'
  | 'ConnectionFailed'
  | 'TlsFailed'
  | 'AddressNotAllowed'
  | 'RedirectNotFollowed'
  | 'BodyTooLarge'
  | 'SecretUnreadable';

/** One endpoint of the list: the address without its query string, never the secret (AC-1). */
export interface WebhookEndpoint {
  id: string;
  name: string;
  address: string;
  events: WebhookEventType[];
  createdAt: string;
  createdByName: string;
  status: WebhookEndpointStatus;
  statusChangedAt: string | null;
  statusChangedByName: string | null;
  lastDeliveryAt: string | null;
  lastDeliveryStatus: WebhookDeliveryStatus | null;
}

export interface WebhookEndpointsView {
  endpoints: WebhookEndpoint[];
  maxEndpoints: number;
}

/** The answer to a register: the signing secret, shown this once and kept only in the dialog's memory. */
export interface RegisteredWebhookEndpoint {
  id: string;
  secret: string;
}

/** One delivery of the log (AC-7): ids, enums, times and counts — never the message. */
export interface WebhookDelivery {
  id: string;
  eventId: string;
  eventType: WebhookEventType;
  occurredAt: string;
  status: WebhookDeliveryStatus;
  attempts: number;
  lastOutcome: WebhookOutcome | null;
  lastStatusCode: number | null;
  lastAttemptAt: string | null;
  nextAttemptAt: string | null;
}

export interface WebhookDeliveriesView {
  endpoint: { id: string; name: string; address: string; status: WebhookEndpointStatus };
  deliveries: WebhookDelivery[];
  shown: number;
}

export const NAME_TAKEN = 'webhooks.name-taken';
export const ENDPOINT_LIMIT = 'webhooks.limit';
export const ALREADY_CHANGED = 'webhooks.already-changed';
export const DELETED = 'webhooks.deleted';
export const ADDRESS_NOT_ALLOWED = 'webhooks.address-not-allowed';
export const HOST_NOT_FOUND = 'webhooks.host-not-found';

/** The server's codes for the add dialog's fields, and the texts the dialog shows for them. */
const FIELD_TEXTS: Record<string, Record<string, string>> = {
  name: {
    'validation.required': 'webhooks.dialog.nameRequired',
    'validation.too-long': 'webhooks.dialog.nameTooLong',
    'webhooks.name-line-break': 'webhooks.dialog.nameLineBreak',
    [NAME_TAKEN]: 'webhooks.dialog.nameTaken',
  },
  url: {
    'validation.required': 'webhooks.dialog.addressRequired',
    'validation.too-long': 'webhooks.dialog.addressTooLong',
    'webhooks.address-not-https': 'webhooks.dialog.addressNotHttps',
    'webhooks.address-invalid': 'webhooks.dialog.addressInvalid',
    'webhooks.address-user-info': 'webhooks.dialog.addressUserInfo',
    'webhooks.address-fragment': 'webhooks.dialog.addressFragment',
    [ADDRESS_NOT_ALLOWED]: 'webhooks.dialog.addressNotAllowed',
    [HOST_NOT_FOUND]: 'webhooks.dialog.hostNotFound',
  },
  events: {
    'webhooks.event-required': 'webhooks.dialog.eventRequired',
  },
};

/** The text key for a refused field; an unknown code reads as the generic "not valid". */
export function webhookFieldError(field: 'name' | 'url' | 'events', code: string | undefined): string | undefined {
  if (!code) return undefined;
  return FIELD_TEXTS[field][code] ?? 'validation.invalid';
}

/** Why the authenticator code was refused, or why a register or enable failed otherwise. */
export type CodeFailure = 'code-required' | 'invalid-code' | 'locked' | 'limit' | 'changed' | 'server';

export function codeFailureOf(error: unknown): CodeFailure | undefined {
  if (!(error instanceof ApiError)) return 'server';
  if (error.status === 423) return 'locked';
  if (error.code === 'auth.invalid-code') return 'invalid-code';
  if (error.code === ENDPOINT_LIMIT) return 'limit';
  if (error.code === ALREADY_CHANGED || error.code === DELETED) return 'changed';
  if (error.status === 400 || error.code === NAME_TAKEN) return undefined;
  return 'server';
}

export const notDeletedCount = (view: WebhookEndpointsView) => view.endpoints.filter((endpoint) => endpoint.status !== 'Deleted').length;
