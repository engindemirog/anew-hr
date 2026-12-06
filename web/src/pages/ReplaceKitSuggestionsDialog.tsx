import { useTranslation } from 'react-i18next';
import { Dialog } from '../shell/Dialog';

interface ReplaceKitSuggestionsDialogProps {
  /** The suggestions not yet decided, which a new answer replaces. */
  count: number;
  onCancel: () => void;
  onConfirm: () => void;
}

/**
 * Asking for interview questions again while suggestions are undecided (spec 0018, Requirement 5): names how many
 * will be replaced and that the kit's questions stay. Cancelling sends nothing; the request runs after the dialog has
 * closed, so focus is back on the suggest button while it runs.
 */
export function ReplaceKitSuggestionsDialog({ count, onCancel, onConfirm }: ReplaceKitSuggestionsDialogProps) {
  const { t } = useTranslation();
  return (
    <Dialog title={t('kit.replaceTitle')} onClose={onCancel}>
      <p className="replace-suggestions-body">{t('kit.replaceBody', { count })}</p>
      <div className="dialog-actions">
        <button type="button" className="button-secondary" data-autofocus onClick={onCancel}>
          {t('dialog.cancel')}
        </button>
        <button type="button" className="button-primary" onClick={onConfirm}>
          {t('kit.replaceConfirm')}
        </button>
      </div>
    </Dialog>
  );
}
