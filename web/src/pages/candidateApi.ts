import type { ApiClient } from '../auth/apiClient';
import type { Role } from '../auth/useAuth';
import { managesPositions, POSITIONS_URL } from './positionBadges';

export const CANDIDATES_URL = '/api/v1/candidates';

export type CandidateSource = 'Email' | 'Referral' | 'JobBoard' | 'Other';
export const CANDIDATE_SOURCES: CandidateSource[] = ['Email', 'Referral', 'JobBoard', 'Other'];

export type ConsentStatus = 'NotGiven' | 'Given' | 'Withdrawn';
export type ApplicationStage = 'Screening' | 'Interview' | 'Offer' | 'Outcome';

/** One row of the Candidates list (spec 0010, Requirement 4). Dates are `yyyy-MM-dd` (UTC calendar dates). */
export interface CandidateListItem {
  id: string;
  businessId: string;
  fullName: string;
  source: CandidateSource;
  consentStatus: ConsentStatus;
  retentionEndsOn: string;
  retentionEnded: boolean;
}

/** An application on the candidate's record: the position named, HR only. */
export interface CandidateApplication {
  id: string;
  positionId: string;
  positionBusinessId: string;
  positionTitle: string;
  stage: ApplicationStage;
  appliedAt: string;
}

export interface CandidateDetails extends CandidateListItem {
  email: string | null;
  phone: string | null;
  consentDate: string | null;
  createdAt: string;
  /** Sent back with a consent change: one from an older version is refused as changed meanwhile (Requirement 5). */
  version: number;
  applications: CandidateApplication[];
  /** Spec 0022: created by a CSV import (its record of change names the import). */
  addedByImport: boolean;
}

/**
 * An application as every screening view shows it (spec 0010, Requirement 7): the server sends the candidate's
 * business id, never a name or contact data, for every role.
 */
export interface MaskedApplication {
  id: string;
  candidateBusinessId: string;
  stage: ApplicationStage;
  masked: boolean;
  appliedAt: string;
}

/** HR Specialists and HR Managers record and see candidates; nobody else (spec 0010, Requirement 8). */
export const managesCandidates = (role: Role) => managesPositions(role);

/** The one change each consent status allows (spec 0010, Requirement 5). */
export const NEXT_CONSENT: Record<ConsentStatus, ConsentStatus> = { NotGiven: 'Given', Given: 'Withdrawn', Withdrawn: 'Given' };

export const candidateUrl = (id: string) => `${CANDIDATES_URL}/${encodeURIComponent(id)}`;
export const positionApplicationsUrl = (positionId: string) => `${POSITIONS_URL}/${encodeURIComponent(positionId)}/applications`;

/** Today's UTC calendar date, `yyyy-MM-dd`: the server's "today" (the organization has no time zone yet). */
export function utcToday(now: Date = new Date()): string {
  return now.toISOString().slice(0, 10);
}

/** A `yyyy-MM-dd` date moved by whole years and days in the UTC calendar; 29 February + 1 year is 28 February, as on the server. */
export function shiftDate(iso: string, { years = 0, days = 0 }: { years?: number; days?: number }): string {
  const [y, m, d] = iso.split('-').map(Number);
  const year = y + years;
  const lastDay = new Date(Date.UTC(year, m, 0)).getUTCDate();
  const date = new Date(Date.UTC(year, m - 1, Math.min(d, lastDay) + days));
  return date.toISOString().slice(0, 10);
}

/** A calendar date in the person's language; read as UTC so it never shifts a day (spec 0010, Retention end). */
export function formatDate(iso: string, language: string): string {
  return new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(`${iso}T00:00:00Z`));
}

export const candidateApi = {
  recordConsent: (api: ApiClient, candidate: CandidateDetails, status: ConsentStatus, date: string) =>
    api.request<CandidateDetails>(`${candidateUrl(candidate.id)}/consent`, { method: 'POST', body: { status, date, version: candidate.version } }),
  addApplication: (api: ApiClient, candidateId: string, positionId: string) =>
    api.request<CandidateDetails>(`${candidateUrl(candidateId)}/applications`, { method: 'POST', body: { positionId } }),
};
