import { useTranslation } from 'react-i18next';
import type { Verdict } from './matchApi';

/**
 * The verdict pill of brief Screen 1 (spec 0016): MET green, UNCERTAIN amber, NOT MET red — the word always shown,
 * never colour alone (BR-02).
 */
export function VerdictPill({ verdict }: { verdict: Verdict }) {
  const { t } = useTranslation();
  return <span className={`verdict-pill verdict-pill-${verdict}`}>{t(`match.verdict.${verdict}`)}</span>;
}
