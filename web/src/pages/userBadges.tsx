import { useTranslation } from 'react-i18next';
import type { Role } from '../auth/useAuth';

export type UserStatus = 'Invited' | 'Active' | 'Deactivated';

export const ROLES: Role[] = ['Admin', 'HrManager', 'HrSpecialist', 'HiringManager', 'Employee'];

export const USERS_URL = '/api/v1/users';
export const SET_PASSWORD_URL = '/api/v1/setup-links/password';

/** The once-shown answer of adding a user or issuing a new link (spec 0005, AC-1). */
export interface IssuedSetupLink {
  userId: string;
  token: string;
  validUntil: string;
}

/** The link the invited person opens: the secret sits in the fragment, which no server receives (AC-11). */
export function setupLinkOf(token: string): string {
  return `${window.location.origin}/set-password#t=${token}`;
}

export function RoleBadge({ role }: { role: Role }) {
  const { t } = useTranslation();
  return <span className={`role-badge role-badge-${role}`}>{t(`roles.${role}`)}</span>;
}

/** Invited amber, Active green, Deactivated grey (spec 0005, User experience). */
export function StatusBadge({ status }: { status: UserStatus }) {
  const { t } = useTranslation();
  return <span className={`status-badge user-status-${status}`}>{t(`userStatus.${status}`)}</span>;
}

/** On green, Off grey; the word is always shown, never colour alone (spec 0007, User experience). */
export function SecondFactorBadge({ on }: { on: boolean }) {
  const { t } = useTranslation();
  const state = on ? 'On' : 'Off';
  return <span className={`status-badge second-factor-${state}`}>{t(`userDetails.secondFactor.${state}`)}</span>;
}
