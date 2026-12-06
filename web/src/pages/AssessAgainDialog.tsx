import { useTranslation } from 'react-i18next';
import { Dialog } from '../shell/Dialog';

interface AssessAgainDialogProps {
  onCancel: () => void;
  onConfirm: () => void;
}

/**
 * Assessing again (spec 0016, Requirement 5): a new paid call; human verdicts stay with the assessment they were made
 * on. Cancelling sends nothing. The request runs after the dialog has closed, so focus is back on Assess again.
 */
export function AssessAgainDialog({ onCancel, onConfirm }: AssessAgainDialogProps) {
  const { t } = useTranslation();
  return (
    <Dialog title={t('match.againTitle')} onClose={onCancel}>
      <p className="match-again-body">{t('match.againBody')}</p>
      <div className="dialog-actions">
        <button type="button" className="button-secondary" data-autofocus onClick={onCancel}>
          {t('dialog.cancel')}
        </button>
        <button type="button" className="button-primary" onClick={onConfirm}>
          {t('match.againConfirm')}
        </button>
      </div>
    </Dialog>
  );
}
