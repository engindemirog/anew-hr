import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { StageBadge } from './candidateBadges';
import type { ComparisonCell, ComparisonColumn } from './comparisonApi';
import { ArchivedBadge } from './pipelineBadges';
import { VerdictPill } from './verdictBadges';

/**
 * A column's head below its business id (spec 0017, Columns): "[Masked profile]", the stage pill, "Archived", then what is
 * shown of the newest assessment — spec 0016's summary ("7/9 met · 2 uncertain · 1 by a person") or the column's state —
 * the earlier-engine-version mark, and the link to the Application screen, where every action lives.
 */
export function ColumnDetails({ column }: { column: ComparisonColumn }) {
  const { t } = useTranslation();
  const summary = column.state === 'Assessed' ? column.summary : null;
  return (
    <div className="comparison-head">
      <strong className="masked-profile">{t('applications.maskedProfile')}</strong>
      <span className="comparison-head-badges">
        <StageBadge stage={column.stage} />
        {column.archived && <ArchivedBadge />}
      </span>
      {summary && (
        <p className="comparison-summary">
          <span className="comparison-summary-figure">{t('comparison.summary', { met: String(summary.met), total: String(summary.total) })}</span>
          {summary.uncertain > 0 && <span> · {t('match.uncertainCount', { count: summary.uncertain })}</span>}
          {summary.byPerson > 0 && <span> · {t('match.byPerson', { count: summary.byPerson })}</span>}
        </p>
      )}
      {column.state !== 'Assessed' && <p className="comparison-state">{t(`comparison.state.${column.state}`)}</p>}
      {column.earlierEngineVersion && column.state !== 'RetentionEnded' && <p className="comparison-earlier">{t('comparison.earlierVersion')}</p>}
      <Link to={`/applications/${encodeURIComponent(column.applicationId)}`} className="comparison-open" aria-label={t('comparison.openApplicationLabel', { businessId: column.candidateBusinessId })}>
        {t('comparison.openApplication')}
      </Link>
    </div>
  );
}

/** The cell's verdict: the pill with its word, and "by a person" as text when it is a person's (never colour alone). */
export function CellVerdict({ cell }: { cell: ComparisonCell }) {
  const { t } = useTranslation();
  return (
    <span className="comparison-verdict">
      <VerdictPill verdict={cell.verdict} />
      {cell.byPerson && <span className="comparison-by-person">{t('comparison.byPerson')}</span>}
    </span>
  );
}

/** What a cell shows where there is no verdict: "Not assessed" for a missing row, else "No verdict shown" for the column's state. */
export function NoVerdict({ column }: { column: ComparisonColumn }) {
  const { t } = useTranslation();
  return <span className="comparison-none">{column.state === 'Assessed' ? t('comparison.notAssessedCell') : t('comparison.noVerdict')}</span>;
}
