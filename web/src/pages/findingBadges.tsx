import { useTranslation } from 'react-i18next';
import type { Finding } from './kitApi';

/**
 * An interviewer's finding as the verdict badges draw it (spec 0018, Design reference): Met green, Not met red, Still
 * unclear amber, Not covered grey — upper case, the word always shown, never colour alone.
 */
export function FindingBadge({ finding }: { finding: Finding }) {
  const { t } = useTranslation();
  return <span className={`finding-badge finding-badge-${finding}`}>{t(`scorecard.finding.${finding}`)}</span>;
}
