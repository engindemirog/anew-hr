import type { ApiClient } from '../auth/apiClient';
import { criteriaUrl, criterionUrl, type CriterionType } from './criterionBadges';
import type { PositionDetails } from './positionBadges';

/** What HR writes on a criterion (spec 0009, Requirement 1). */
export interface CriterionValues {
  text: string;
  type: CriterionType;
  note: string;
}

/**
 * The criteria changes (spec 0009). Each sends the position's version the screen was loaded with and
 * answers the position's details, with its criteria and new version.
 */
export const criteriaApi = {
  add: (api: ApiClient, position: PositionDetails, values: CriterionValues) =>
    api.request<PositionDetails>(criteriaUrl(position.id), { method: 'POST', body: { ...values, version: position.version } }),
  edit: (api: ApiClient, position: PositionDetails, criterionId: string, values: CriterionValues) =>
    api.request<PositionDetails>(criterionUrl(position.id, criterionId), { method: 'PUT', body: { ...values, version: position.version } }),
  move: (api: ApiClient, position: PositionDetails, criterionId: string, direction: 'up' | 'down') =>
    api.request<PositionDetails>(`${criterionUrl(position.id, criterionId)}/move`, { method: 'POST', body: { direction, version: position.version } }),
  remove: (api: ApiClient, position: PositionDetails, criterionId: string) =>
    api.request<PositionDetails>(`${criterionUrl(position.id, criterionId)}/remove`, { method: 'POST', body: { version: position.version } }),
};
