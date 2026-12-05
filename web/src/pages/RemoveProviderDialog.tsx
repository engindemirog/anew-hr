import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { DialogAlert, problemOf, type DialogProblem } from './engineDialogParts';
import { engineRemoveUrl, type EngineProviderSetup } from './engineProviderApi';

interface RemoveProviderDialogProps {
  setup: EngineProviderSetup;
  onClose: () => void;
  onRemoved: () => void;
  onReload: () => void;
}

/** Engine provider → Remove (spec 0013, AC-1): says the key is deleted for good and engine features stop. */
export function RemoveProviderDialog({ setup, onClose, onRemoved, onReload }: RemoveProviderDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [removing, setRemoving] = useState(false);
  const [problem, setProblem] = useState<DialogProblem>();

  async function remove() {
    setRemoving(true);
    setProblem(undefined);
    try {
      await api.request(engineRemoveUrl(setup.version), { method: 'DELETE' });
      onRemoved();
    } catch (failure) {
      setRemoving(false);
      setProblem((previous) => problemOf(failure, previous));
    }
  }

  return (
    <Dialog title={t('engineProvider.removeHeading')} onClose={onClose} busy={removing}>
      <DialogAlert problem={problem} serverText={t('engineProvider.removeError')} onReload={onReload} />
      <p>{t('engineProvider.removeBody')}</p>
      <div className="dialog-actions">
        <button type="button" className="button-secondary" disabled={removing} onClick={onClose}>
          {t('dialog.cancel')}
        </button>
        <button type="button" className="button-danger-solid" disabled={removing} aria-busy={removing || undefined} data-autofocus onClick={() => void remove()}>
          {removing ? t('engineProvider.removing') : t('engineProvider.remove')}
        </button>
      </div>
    </Dialog>
  );
}
