import { useTranslation } from 'react-i18next';
import { POSITIONS_URL } from './positionBadges';

export type CriterionType = 'Required' | 'Preferred';

export const CRITERION_TYPES: CriterionType[] = ['Required', 'Preferred'];

/** One criterion as the position's details answer it (spec 0009): text and note as written (BR-12c). */
export interface Criterion {
  id: string;
  text: string;
  type: CriterionType;
  note: string;
  /** Added from an engine suggestion (spec 0014): shown as such to everyone who sees the criteria. */
  fromSuggestion?: boolean;
}

/** At most 30 criteria per position (spec 0009, Requirement 3). */
export const MAX_CRITERIA = 30;

export const criteriaUrl = (positionId: string) => `${POSITIONS_URL}/${encodeURIComponent(positionId)}/criteria`;

export const criterionUrl = (positionId: string, criterionId: string) => `${criteriaUrl(positionId)}/${encodeURIComponent(criterionId)}`;

/**
 * Required or Preferred, upper case like the brief's verdict badges but neutral: never the green, amber or
 * red of Met, Uncertain or NotMet, so a type is never read as a verdict (spec 0009, Design reference). The
 * word is always shown, never colour alone.
 */
export function CriterionTypeBadge({ type }: { type: CriterionType }) {
  const { t } = useTranslation();
  return <span className={`criterion-type-badge criterion-type-${type}`}>{t(`criterionType.${type}`)}</span>;
}

/** The violet ENGINE SUGGESTION pill (spec 0014): a process state, never a verdict's colour; the words always shown. */
export function EngineSuggestionPill() {
  const { t } = useTranslation();
  return <span className="engine-suggestion-pill">{t('suggestions.pill')}</span>;
}
