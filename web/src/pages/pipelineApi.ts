import type { ApiClient } from '../auth/apiClient';
import type { ApplicationStage } from './candidateApi';
import type { CvEvidenceState } from './cvApi';
import { POSITIONS_URL, type PositionStatus } from './positionBadges';

export const APPLICATIONS_URL = '/api/v1/applications';

/** The pipeline's stages in order (spec 0011): a move is one step forward or back. */
export const STAGES: ApplicationStage[] = ['Screening', 'Interview', 'Offer', 'Outcome'];

export type ArchiveReason = 'DoesNotMeetCriteria' | 'CandidateWithdrew' | 'NoResponse' | 'OfferDeclined' | 'PositionClosedOrFilled' | 'Other';
export const ARCHIVE_REASONS: ArchiveReason[] = ['DoesNotMeetCriteria', 'CandidateWithdrew', 'NoResponse', 'OfferDeclined', 'PositionClosedOrFilled', 'Other'];

export type HistoryAction = 'Added' | 'Moved' | 'Archived' | 'Restored';

/** One application on the Pipeline screen, masked for every role (spec 0011, Requirement 9). */
export interface PipelineCard {
  id: string;
  candidateBusinessId: string;
  stage: ApplicationStage;
  masked: boolean;
  appliedAt: string;
  inStageSince: string;
  archived: boolean;
  archivedAt: string | null;
  archiveReason: ArchiveReason | null;
}

export interface PositionPipeline {
  positionId: string;
  positionBusinessId: string;
  positionTitle: string;
  positionStatus: PositionStatus;
  applications: PipelineCard[];
}

/** A line of an application's history: who decided, when, what, and the rationale as written. */
export interface HistoryLine {
  at: string;
  actorName: string;
  action: HistoryAction;
  fromStage: ApplicationStage | null;
  toStage: ApplicationStage;
  archiveReason: ArchiveReason | null;
  rationale: string | null;
}

export interface ApplicationDetails {
  id: string;
  candidateBusinessId: string;
  positionId: string;
  positionBusinessId: string;
  positionTitle: string;
  stage: ApplicationStage;
  masked: boolean;
  appliedAt: string;
  inStageSince: string;
  archived: boolean;
  archivedAt: string | null;
  archiveReason: ArchiveReason | null;
  retentionEnded: boolean;
  /** Sent back with every decision: one from an older view is refused as changed meanwhile (Requirement 2). */
  version: number;
  history: HistoryLine[];
  /** Spec 0015: whether a CV is on file and its text was read, with its upload time; never its content. */
  evidence: CvEvidenceState;
  evidenceUploadedAt: string | null;
}

export const pipelineUrl = (positionId: string) => `${POSITIONS_URL}/${encodeURIComponent(positionId)}/pipeline`;
export const applicationUrl = (id: string) => `${APPLICATIONS_URL}/${encodeURIComponent(id)}`;

/** The stage one step forward or back, or none at the ends. */
export function nextStage(stage: ApplicationStage): ApplicationStage | undefined {
  return STAGES[STAGES.indexOf(stage) + 1];
}

export function previousStage(stage: ApplicationStage): ApplicationStage | undefined {
  const index = STAGES.indexOf(stage);
  return index > 0 ? STAGES[index - 1] : undefined;
}

/** The rationale's bounds after trimming (spec 0011, Requirement 2); the server decides, the dialog counts. */
export const RATIONALE_MIN = 10;
export const RATIONALE_MAX = 1000;

/**
 * A rationale's length after trimming in characters as the server and the database count them: code points, so an
 * emoji is one character, not the two UTF-16 units of `.length` (review round 1, M-1).
 */
export function rationaleLength(text: string): number {
  return [...text.trim()].length;
}

export const pipelineApi = {
  move: (api: ApiClient, application: ApplicationDetails, toStage: ApplicationStage, rationale: string) =>
    api.request<ApplicationDetails>(`${applicationUrl(application.id)}/moves`, { method: 'POST', body: { toStage, rationale, version: application.version } }),
  archive: (api: ApiClient, application: ApplicationDetails, reason: ArchiveReason | null, rationale: string) =>
    api.request<ApplicationDetails>(`${applicationUrl(application.id)}/archive`, { method: 'POST', body: { reason, rationale, version: application.version } }),
  restore: (api: ApiClient, application: ApplicationDetails, rationale: string) =>
    api.request<ApplicationDetails>(`${applicationUrl(application.id)}/restore`, { method: 'POST', body: { rationale, version: application.version } }),
};
