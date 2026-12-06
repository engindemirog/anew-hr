import type { ApiClient } from '../auth/apiClient';
import type { ApplicationStage } from './candidateApi';
import type { ComparisonCell } from './comparisonApi';
import type { CriterionType } from './criterionBadges';
import type { Finding } from './kitApi';
import type { MatchSummary } from './matchApi';
import { applicationUrl } from './pipelineApi';
import type { PositionStatus } from './positionBadges';

/** Whether the summary is shown, or only its head because the candidate's retention end has passed (spec 0019, States). */
export type SummaryState = 'Shown' | 'RetentionEnded';

/** What is shown of the newest assessment. */
export type SummaryEvidence = 'Assessed' | 'NotAssessed' | 'CvReplaced' | 'CvRemoved';

/** At a glance: the card's summary while its evidence is stored, the earlier-version mark, and the interviews recorded. */
export interface SummaryGlance {
  evidence: SummaryEvidence;
  earlierEngineVersion: boolean;
  assessment: MatchSummary | null;
  interviews: number;
  /** The latest interview date (yyyy-mm-dd); none without an interview. */
  latestInterview: string | null;
}

export interface SummaryQuestion {
  id: string;
  question: string;
  listenFor: string | null;
}

/** An interviewer's finding on the criterion, as written; marked when recorded before the newest assessment. */
export interface SummaryFinding {
  scorecardId: string;
  interviewer: string;
  interviewDate: string;
  finding: Finding;
  note: string | null;
  beforeAssessment: boolean;
}

/** One current criterion: its CV evidence as a comparison cell (none when not shown), its two flags, kit questions and findings. */
export interface SummaryBlock {
  criterionId: string;
  text: string;
  type: CriterionType;
  evidence: ComparisonCell | null;
  stillOpen: boolean;
  findingsDiffer: boolean;
  questions: SummaryQuestion[];
  findings: SummaryFinding[];
}

/** One shown scorecard, as spec 0018's Scorecards line counts it. */
export interface SummaryInterview {
  scorecardId: string;
  interviewer: string;
  interviewDate: string;
  submittedAt: string;
  met: number;
  notMet: number;
  stillUnclear: number;
  notCovered: number;
  beforeAssessment: boolean;
}

/**
 * The Candidate summary as the server answers it (spec 0019): masked (business id only), the same for HR and the Hiring
 * Manager, composed from stored records; no score, rank or recommendation member (AC-4).
 */
export interface CandidateSummary {
  applicationId: string;
  candidateBusinessId: string;
  stage: ApplicationStage;
  archived: boolean;
  positionId: string;
  positionBusinessId: string;
  positionTitle: string;
  positionStatus: PositionStatus;
  preparedAt: string;
  state: SummaryState;
  glance: SummaryGlance | null;
  stillOpen: string[];
  findingsDiffer: string[];
  blocks: SummaryBlock[];
  interviews: SummaryInterview[];
}

export const summaryUrl = (applicationId: string) => `${applicationUrl(applicationId)}/candidate-summary`;

/** The screen's address under the application. */
export const summaryPath = (applicationId: string) => `/applications/${encodeURIComponent(applicationId)}/summary`;

/** The history state a scorecard opened from the summary carries, so its back link returns here (plan amendment A-7). */
export const FROM_SUMMARY = { from: 'summary' } as const;

export const summaryApi = {
  get: (api: ApiClient, applicationId: string) => api.request<CandidateSummary>(summaryUrl(applicationId)),
};

/** The id of a criterion block on the page, the target of the jump links. */
export const blockId = (criterionId: string) => `summary-block-${criterionId}`;
