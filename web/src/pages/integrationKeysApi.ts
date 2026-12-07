import { ApiError } from '../auth/apiClient';

/** Spec 0023: the organization's integration keys (Administrators only). */
export const INTEGRATION_KEYS_URL = '/api/v1/integration-keys';
export const revokeIntegrationKeyUrl = (id: string) => `${INTEGRATION_KEYS_URL}/${id}/revoke`;

export type IntegrationPermission = 'ReadPositions' | 'ReadApplications';
export const INTEGRATION_PERMISSIONS: IntegrationPermission[] = ['ReadPositions', 'ReadApplications'];

export type IntegrationKeyStatus = 'Active' | 'Expired' | 'Revoked';

/** The expiry choices in days (spec 0023, What a key is); 90 is preselected. */
export const EXPIRY_DAYS = [30, 90, 180, 365] as const;
export const DEFAULT_EXPIRY_DAYS = 90;

/** One key of the list: its public identifier only, never the key text (AC-1). */
export interface IntegrationKey {
  id: string;
  name: string;
  publicId: string;
  permissions: IntegrationPermission[];
  createdAt: string;
  createdByName: string;
  expiresAt: string;
  status: IntegrationKeyStatus;
  revokedAt: string | null;
  revokedByName: string | null;
  lastUsedAt: string | null;
}

export interface IntegrationKeysView {
  keys: IntegrationKey[];
  maxActive: number;
}

/** The answer to a create: the key text, shown this once and kept only in the dialog's memory. */
export interface CreatedIntegrationKey {
  id: string;
  key: string;
}

export const NAME_TAKEN = 'integration-keys.name-taken';
export const KEY_LIMIT = 'integration-keys.limit';
export const ALREADY_REVOKED = 'integration-keys.already-revoked';

/** The server's codes for the create dialog's fields, and the texts the dialog shows for them. */
const FIELD_TEXTS: Record<string, string> = {
  'validation.required': 'integrationKeys.dialog.nameRequired',
  'validation.too-long': 'integrationKeys.dialog.nameTooLong',
  'integration-keys.name-line-break': 'integrationKeys.dialog.nameLineBreak',
  [NAME_TAKEN]: 'integrationKeys.dialog.nameTaken',
  'integration-keys.permission-required': 'integrationKeys.dialog.permissionRequired',
};

/** The text key for a refused name or permissions field; an unknown code reads as the generic "not valid". */
export function keyFieldError(code: string | undefined): string | undefined {
  if (!code) return undefined;
  return FIELD_TEXTS[code] ?? 'validation.invalid';
}

/** Why the authenticator code was refused (spec 0004's code step), or why the create failed otherwise. */
export type CreateFailure = 'code-required' | 'invalid-code' | 'locked' | 'limit' | 'server';

export function createFailureOf(error: unknown): CreateFailure | undefined {
  if (!(error instanceof ApiError)) return 'server';
  if (error.status === 423) return 'locked';
  if (error.code === 'auth.invalid-code') return 'invalid-code';
  if (error.code === KEY_LIMIT) return 'limit';
  if (error.status === 400 || error.code === NAME_TAKEN) return undefined;
  return 'server';
}

export const activeCount = (view: IntegrationKeysView) => view.keys.filter((key) => key.status === 'Active').length;
