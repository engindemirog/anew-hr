import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { languageUrl, type LanguageOverviewItem } from './languageApi';

interface RemoveLanguageDialogProps {
  language: LanguageOverviewItem;
  /** The organization's default, which the language's people see from their next screen on. */
  defaultName: string;
  onClose: () => void;
  onRemoved: () => void;
}

/** Languages → Remove (spec 0006, AC-8): confirms by name, says what happens to its people and translations. */
export function RemoveLanguageDialog({ language, defaultName, onClose, onRemoved }: RemoveLanguageDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [removing, setRemoving] = useState(false);
  const [serverError, setServerError] = useState(0);
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (serverError > 0) alertRef.current?.focus();
  }, [serverError]);

  async function remove() {
    setRemoving(true);
    try {
      await api.request(languageUrl(language.tag), { method: 'DELETE' });
      onRemoved();
    } catch {
      setRemoving(false);
      setServerError((value) => value + 1);
    }
  }

  return (
    <Dialog title={t('removeLanguage.heading', { name: language.name })} onClose={onClose} busy={removing}>
      {serverError > 0 && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={serverError}>
          {t('removeLanguage.serverError')}
        </p>
      )}
      <p>{t('removeLanguage.body', { name: language.name, default: defaultName, tag: language.tag })}</p>
      <div className="dialog-actions">
        <button type="button" className="button-secondary" disabled={removing} onClick={onClose}>
          {t('dialog.cancel')}
        </button>
        <button type="button" className="button-danger-solid" disabled={removing} aria-busy={removing || undefined} data-autofocus onClick={() => void remove()}>
          {removing ? t('removeLanguage.removing') : t('removeLanguage.confirm')}
        </button>
      </div>
    </Dialog>
  );
}
