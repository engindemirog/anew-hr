import { useTranslation } from 'react-i18next';
import type { ApplicationStage, ConsentStatus } from './candidateApi';

/** Given green, Not given grey, Withdrawn amber; the word is always shown, never colour alone (spec 0010, Design reference). */
export function ConsentBadge({ status }: { status: ConsentStatus }) {
  const { t } = useTranslation();
  return <span className={`status-badge consent-status-${status}`}>{t(`consentStatus.${status}`)}</span>;
}

/** "Retention period ended" in red, with its words (spec 0010, Design reference). */
export function RetentionEndedBadge() {
  const { t } = useTranslation();
  return <span className="status-badge retention-ended">{t('candidateRecord.retentionEnded')}</span>;
}

/** A stage pill in the violet of process states (docs/conventions.md, Badges); the word is always shown. */
export function StageBadge({ stage }: { stage: ApplicationStage }) {
  const { t } = useTranslation();
  return <span className={`status-badge stage-badge stage-${stage}`}>{t(`applicationStage.${stage}`)}</span>;
}
