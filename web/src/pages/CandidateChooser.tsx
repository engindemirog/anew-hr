import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { StageBadge } from './candidateBadges';
import { MOST } from './comparisonApi';
import { ArchivedBadge } from './pipelineBadges';
import type { PipelineCard } from './pipelineApi';

interface CandidateChooserProps {
  /** The position's applications in the columns' order (added first, ties by business id). */
  cards: PipelineCard[];
  chosen: string[];
  onToggle: (id: string, checked: boolean) => void;
  /** Set when a fifth tick was refused; its `at` re-announces a repeat. */
  refused?: { at: number };
}

/**
 * **Choose candidates** (spec 0017, Flow): one checkbox per application, masked as on the Pipeline (`#A-NNNN · [Masked
 * profile] · stage`, "Archived"), in a fieldset with its legend and hint. The count chosen and a refused fifth tick are
 * announced politely; a refused box stays unticked.
 */
export function CandidateChooser({ cards, chosen, onToggle, refused }: CandidateChooserProps) {
  const { t } = useTranslation();
  const hintId = useId();
  return (
    <fieldset className="card comparison-chooser" aria-describedby={hintId}>
      <legend className="comparison-chooser-legend">{t('comparison.choose')}</legend>
      <div role="status" aria-live="polite" className="comparison-chooser-status">
        <p id={hintId} className="field-hint">
          {t('comparison.chooseHint')} {t('comparison.chosen', { count: chosen.length, most: String(MOST) })}
        </p>
        {refused && (
          <p key={refused.at} className="form-message form-message-error">
            {t('comparison.fifth')}
          </p>
        )}
      </div>
      <ul className="comparison-options">
        {cards.map((card) => (
          <li key={card.id}>
            <label className="comparison-option">
              <input type="checkbox" checked={chosen.includes(card.id)} onChange={(event) => onToggle(card.id, event.target.checked)} />
              <span className="masked-id">#{card.candidateBusinessId}</span> · <strong className="masked-profile">{t('applications.maskedProfile')}</strong> ·{' '}
              <StageBadge stage={card.stage} />
              {card.archived && (
                <>
                  {' '}
                  <ArchivedBadge />
                </>
              )}
            </label>
          </li>
        ))}
      </ul>
    </fieldset>
  );
}
