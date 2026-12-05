import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { criteriaApi } from './criteriaApi';
import type { Criterion } from './criterionBadges';
import type { PositionDetails } from './positionBadges';

type Refusal = 'changed' | 'notDraft' | 'notFound' | 'serverError';

const REFUSALS: Record<string, Refusal> = {
  'positions.changed': 'changed',
  'positions.not-draft': 'notDraft',
  'not-found': 'notFound',
};

interface RemoveCriterionDialogProps {
  position: PositionDetails;
  criterion: Criterion;
  onClose: () => void;
  onRemoved: (position: PositionDetails) => void;
  onReload: () => void;
}

/**
 * Remove a criterion (spec 0009, Requirement 4): names it and says it cannot be restored. It sends the
 * position's version; a refusal stays in the dialog, with Reload where the view was outdated.
 */
export function RemoveCriterionDialog({ position, criterion, onClose, onRemoved, onReload }: RemoveCriterionDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [removing, setRemoving] = useState(false);
  const [refusal, setRefusal] = useState<{ kind: Refusal; at: number }>();
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  async function confirm() {
    setRemoving(true);
    try {
      onRemoved(await criteriaApi.remove(api, position, criterion.id));
    } catch (error) {
      const code = error instanceof ApiError ? error.code : undefined;
      setRefusal({ kind: (code && REFUSALS[code]) || 'serverError', at: Date.now() });
      setRemoving(false);
    }
  }

  const settled = refusal && refusal.kind !== 'serverError';
  return (
    <Dialog title={t('removeCriterion.title')} onClose={onClose} busy={removing}>
      {/* The criterion's text is a text node: markup in it shows as written (BR-12b). */}
      <p className="remove-criterion-body">{t('removeCriterion.body', { text: criterion.text })}</p>
      {refusal && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
          {t(`removeCriterion.${refusal.kind}`)}
        </p>
      )}
      <div className="dialog-actions">
        <button type="button" className="button-secondary" disabled={removing} onClick={onClose}>
          {t('dialog.cancel')}
        </button>
        {settled && (
          <button type="button" className="button-primary" onClick={onReload}>
            {t('removeCriterion.reload')}
          </button>
        )}
        {!settled && (
          <button type="button" className="button-danger-solid" disabled={removing} aria-busy={removing || undefined} data-autofocus onClick={() => void confirm()}>
            {removing ? t('removeCriterion.removing') : t('removeCriterion.confirm')}
          </button>
        )}
      </div>
    </Dialog>
  );
}
