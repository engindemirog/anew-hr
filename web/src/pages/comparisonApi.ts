import type { ApiClient } from '../auth/apiClient';
import type { ApplicationStage } from './candidateApi';
import type { CriterionType } from './criterionBadges';
import type { MatchRow, MatchSummary, Verdict } from './matchApi';
import type { PipelineCard } from './pipelineApi';
import { POSITIONS_URL } from './positionBadges';

/** A comparison holds two to four applications of one position (spec 0017, At most four). */
export const FEWEST = 2;
export const MOST = 4;

/** What a column shows of its application's newest assessment (Requirement 4). */
export type ColumnState = 'Assessed' | 'NotAssessed' | 'CvReplaced' | 'CvRemoved' | 'RetentionEnded';

export interface ComparisonCriterion {
  id: string;
  text: string;
  type: CriterionType;
}

/** A cell: the effective verdict (a person's newest, else the engine's as the card shows it) and the card's own row as evidence. */
export interface ComparisonCell {
  criterionId: string;
  verdict: Verdict;
  byPerson: boolean;
  evidence: MatchRow;
}

/** A column, masked: the business id, stage and archive state, its state, and — when assessed — the card's summary and the cells. */
export interface ComparisonColumn {
  applicationId: string;
  candidateBusinessId: string;
  stage: ApplicationStage;
  archived: boolean;
  state: ColumnState;
  earlierEngineVersion: boolean;
  summary: MatchSummary | null;
  cells: ComparisonCell[];
}

/** The comparison as the server answers it: rows and columns in their order; no score, rank or sort member (AC-6). */
export interface ComparisonView {
  positionId: string;
  positionBusinessId: string;
  positionTitle: string;
  criteria: ComparisonCriterion[];
  columns: ComparisonColumn[];
}

export const comparisonUrl = (positionId: string, applicationIds: string[]) =>
  `${POSITIONS_URL}/${encodeURIComponent(positionId)}/comparison?${applicationIds.map((id) => `applications=${encodeURIComponent(id)}`).join('&')}`;

export const comparisonApi = {
  get: (api: ApiClient, positionId: string, applicationIds: string[]) => api.request<ComparisonView>(comparisonUrl(positionId, applicationIds)),
};

/** The chooser's order is the columns' order: the order the applications were added, ties by business id — never by verdicts. */
export function inColumnOrder(cards: PipelineCard[]): PipelineCard[] {
  const time = (card: PipelineCard) => Date.parse(card.appliedAt);
  return [...cards].sort((a, b) => time(a) - time(b) || (a.candidateBusinessId < b.candidateBusinessId ? -1 : a.candidateBusinessId > b.candidateBusinessId ? 1 : 0));
}
