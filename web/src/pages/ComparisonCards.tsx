import { useTranslation } from 'react-i18next';
import { CellVerdict, ColumnDetails, NoVerdict } from './comparisonParts';
import type { ComparisonView } from './comparisonApi';
import { CriterionTypeBadge } from './criterionBadges';
import { EvidenceDisclosure } from './EvidenceDisclosure';

/**
 * The comparison below 768 px (spec 0017, Mobile): the chosen candidates as a compact list with their summary or state,
 * then one card per criterion — the question on a phone is "how do they compare on this criterion" — listing each
 * candidate's business id, verdict and **Show evidence**. Each card's list is named by its criterion.
 */
export function ComparisonCards({ view }: { view: ComparisonView }) {
  const { t } = useTranslation();
  return (
    <div className="comparison-cards">
      <ul className="comparison-candidates" aria-label={t('comparison.candidates')}>
        {view.columns.map((column) => (
          <li key={column.applicationId} className="card comparison-candidate">
            <span className="masked-id">#{column.candidateBusinessId}</span>
            <ColumnDetails column={column} />
          </li>
        ))}
      </ul>
      {view.criteria.map((criterion) => (
        <section key={criterion.id} className="card comparison-card">
          <h3 className="comparison-card-title">
            <span className="comparison-criterion-text">{criterion.text}</span> <CriterionTypeBadge type={criterion.type} />
          </h3>
          <ul className="comparison-card-list" aria-label={criterion.text}>
            {view.columns.map((column) => {
              const cell = column.cells.find((c) => c.criterionId === criterion.id);
              return (
                <li key={column.applicationId} className="comparison-card-item">
                  <span className="masked-id">#{column.candidateBusinessId}</span>
                  {cell ? (
                    <>
                      <CellVerdict cell={cell} />
                      <EvidenceDisclosure cell={cell} criterion={criterion.text} businessId={column.candidateBusinessId} />
                    </>
                  ) : (
                    <NoVerdict column={column} />
                  )}
                </li>
              );
            })}
          </ul>
        </section>
      ))}
    </div>
  );
}
