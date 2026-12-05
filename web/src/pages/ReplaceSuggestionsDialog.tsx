import { useTranslation } from 'react-i18next';
import { Dialog } from '../shell/Dialog';

interface ReplaceSuggestionsDialogProps {
  /** The suggestions not yet reviewed, which a new answer replaces. */
  count: number;
  onCancel: () => void;
  onConfirm: () => void;
}

/**
 * Asking again while suggestions are still to review (spec 0014, Requirement 6): names how many will be
 * replaced and that decided ones stay. Cancelling sends nothing. The request itself runs after the dialog
 * has closed, so focus is back on Suggest from posting while it runs.
 */
export function ReplaceSuggestionsDialog({ count, onCancel, onConfirm }: ReplaceSuggestionsDialogProps) {
  const { t } = useTranslation();
  return (
    <Dialog title={t('suggestions.replaceTitle')} onClose={onCancel}>
      <p className="replace-suggestions-body">{t('suggestions.replaceBody', { count })}</p>
      <div className="dialog-actions">
        <button type="button" className="button-secondary" data-autofocus onClick={onCancel}>
          {t('dialog.cancel')}
        </button>
        <button type="button" className="button-primary" onClick={onConfirm}>
          {t('suggestions.replaceConfirm')}
        </button>
      </div>
    </Dialog>
  );
}
