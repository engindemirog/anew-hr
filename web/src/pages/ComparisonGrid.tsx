import { useId, type CSSProperties } from 'react';
import { useTranslation } from 'react-i18next';
import { CellVerdict, ColumnDetails, NoVerdict } from './comparisonParts';
import type { ComparisonView } from './comparisonApi';
import { CriterionTypeBadge } from './criterionBadges';
import { EvidenceDisclosure } from './EvidenceDisclosure';

/**
 * The comparison from 768 px (spec 0017, User experience): a real table captioned "Criteria and candidates" — the
 * criterion as the row header (bold, with its type badge), the candidate's business id as the column header, and each
 * column's details (masked profile, stage, summary or state, the link) in a second head row. With four candidates on a
 * narrow screen the table scrolls sideways inside its own focusable region; the criterion column stays fixed at the left.
 */
export function ComparisonGrid({ view }: { view: ComparisonView }) {
  const { t } = useTranslation();
  const captionId = useId();
  return (
    <div className="table-scroll comparison-scroll" role="region" aria-labelledby={captionId} tabIndex={0}>
      <table className="comparison-table" style={{ '--comparison-columns': view.columns.length } as CSSProperties}>
        <caption id={captionId}>{t('comparison.caption')}</caption>
        <thead>
          <tr>
            <th scope="col" className="comparison-criterion-head">
              {t('comparison.criterion')}
            </th>
            {view.columns.map((column) => (
              <th key={column.applicationId} scope="col" className="comparison-candidate-head">
                <span className="masked-id">#{column.candidateBusinessId}</span>
              </th>
            ))}
          </tr>
          <tr className="comparison-details-row">
            <td className="comparison-criterion-head" />
            {view.columns.map((column) => (
              <td key={column.applicationId}>
                <ColumnDetails column={column} />
              </td>
            ))}
          </tr>
        </thead>
        <tbody>
          {view.criteria.map((criterion) => (
            <tr key={criterion.id}>
              <th scope="row" className="comparison-criterion">
                <span className="comparison-criterion-text">{criterion.text}</span> <CriterionTypeBadge type={criterion.type} />
              </th>
              {view.columns.map((column) => {
                const cell = column.cells.find((c) => c.criterionId === criterion.id);
                return (
                  <td key={column.applicationId} className="comparison-cell">
                    {cell ? (
                      <>
                        <CellVerdict cell={cell} />
                        <EvidenceDisclosure cell={cell} criterion={criterion.text} businessId={column.candidateBusinessId} />
                      </>
                    ) : (
                      <NoVerdict column={column} />
                    )}
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
