import { useTranslation } from 'react-i18next';
import type { ArchiveReason } from './pipelineApi';

/** An archive reason in grey, with its words (spec 0011, Design reference). */
export function ArchiveReasonBadge({ reason }: { reason: ArchiveReason }) {
  const { t } = useTranslation();
  return <span className="status-badge archive-reason-badge">{t(`archiveReason.${reason}`)}</span>;
}

/** ARCHIVED in grey, in the place of the stage pill; the word is always shown. */
export function ArchivedBadge() {
  const { t } = useTranslation();
  return <span className="status-badge archived-badge">{t('application.archived')}</span>;
}

/** MASKED SCREENING in violet, as brief Screen 1's pill. */
export function MaskedScreeningBadge() {
  const { t } = useTranslation();
  return <span className="status-badge masked-badge">{t('applications.masked')}</span>;
}
