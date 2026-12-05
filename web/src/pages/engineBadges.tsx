import { useTranslation } from 'react-i18next';
import type { ConnectionTestOutcome } from './engineProviderApi';

/** The tone of each outcome (spec 0013, Design reference): connected green, rate limited amber, not tested grey, refusals red. */
export function outcomeTone(outcome: ConnectionTestOutcome | null): 'success' | 'warning' | 'neutral' | 'danger' {
  switch (outcome) {
    case 'Connected':
      return 'success';
    case 'RateLimited':
      return 'warning';
    case null:
      return 'neutral';
    default:
      return 'danger';
  }
}

/** The connection test's outcome as the brief's pill; the word is always shown, never colour alone. */
export function TestOutcomeBadge({ outcome }: { outcome: ConnectionTestOutcome | null }) {
  const { t } = useTranslation();
  return (
    <span className={`status-badge engine-outcome-badge engine-outcome-${outcomeTone(outcome)}`}>
      {outcome ? t(`engineOutcome.${outcome}`) : t('engineOutcome.NotTested')}
    </span>
  );
}

/** A model's name as people read it; an id the screen does not know is shown as it is. */
export function useModelName() {
  const { t, i18n } = useTranslation();
  return (model: string) => (i18n.exists(`engineModel.${model}`) ? t(`engineModel.${model}`) : model);
}
