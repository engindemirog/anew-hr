import { useTranslation } from 'react-i18next';
import type { Role } from '../auth/useAuth';
import type { Criterion } from './criterionBadges';

export const POSITIONS_URL = '/api/v1/positions';
export const HIRING_MANAGERS_URL = `${POSITIONS_URL}/hiring-managers`;

export type PositionStatus = 'Draft' | 'Open' | 'Closed';

/** A member of staff as the positions API names them: no e-mail (spec 0008, Clarify). */
export interface StaffMember {
  id: string;
  fullName: string;
}

export interface PositionListItem {
  id: string;
  businessId: string;
  title: string;
  unit: string;
  hiringManager: StaffMember | null;
  status: PositionStatus;
  createdAt: string;
}

export interface PositionDetails extends PositionListItem {
  postingText: string;
  openedAt: string | null;
  closedAt: string | null;
  /** Sent back with an edit, a status change or a criteria change: a change from an older one is refused (Requirement 7). */
  version: number;
  /** The criteria on the list, in their order (spec 0009). */
  criteria: Criterion[];
}

/** HR Specialists and HR Managers write positions up and change them; a Hiring Manager only reads (spec 0008). */
export const managesPositions = (role: Role) => role === 'HrSpecialist' || role === 'HrManager';

/** The roles that see Recruiting in the sidebar (spec 0008, User experience). */
export const seesRecruiting = (role: Role) => managesPositions(role) || role === 'HiringManager';

/** Draft amber, Open green, Closed grey; the word is always shown, never colour alone (spec 0008, User experience). */
export function PositionStatusBadge({ status }: { status: PositionStatus }) {
  const { t } = useTranslation();
  return <span className={`status-badge position-status-${status}`}>{t(`positionStatus.${status}`)}</span>;
}

/** A business id in the monospace accent style of the brief's ids (`#A-2041`). */
export function BusinessId({ value }: { value: string }) {
  return <span className="business-id">{value}</span>;
}
