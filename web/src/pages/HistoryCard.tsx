import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import type { HistoryLine } from './pipelineApi';

/**
 * An application's history (spec 0011, Requirement 6): oldest first, each line with its date and time, the
 * deciding staff member, the action, and the rationale exactly as written — a text node, so markup shows as
 * typed and line breaks are kept (CSS pre-wrap), never interpreted.
 */
export function HistoryCard({ history }: { history: HistoryLine[] }) {
  const { t, i18n } = useTranslation();
  const headingId = useId();
  const when = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));
  const stage = (value: string | null) => (value ? t(`applicationStage.${value}`) : '');

  function action(line: HistoryLine): string {
    switch (line.action) {
      case 'Added':
        return t('application.historyAdded', { stage: stage(line.toStage) });
      case 'Moved':
        return t('application.historyMoved', { from: stage(line.fromStage), to: stage(line.toStage) });
      case 'Archived':
        return t('application.historyArchived', { reason: line.archiveReason ? t(`archiveReason.${line.archiveReason}`) : '' });
      case 'Restored':
        return t('application.historyRestored', { stage: stage(line.toStage) });
    }
  }

  return (
    <section className="card history-card" aria-labelledby={headingId}>
      <h3 id={headingId} className="card-title">
        {t('application.history')}
      </h3>
      <ol className="history-list">
        {history.map((line, index) => (
          <li key={`${line.at}-${index}`} className="history-line">
            <p className="history-meta">
              <time dateTime={line.at}>{when(line.at)}</time>
              <span aria-hidden="true"> · </span>
              <span className="history-actor">{line.actorName}</span>
            </p>
            <p className="history-action">{action(line)}</p>
            {line.rationale !== null && <p className="history-rationale">{line.rationale}</p>}
          </li>
        ))}
      </ol>
    </section>
  );
}
