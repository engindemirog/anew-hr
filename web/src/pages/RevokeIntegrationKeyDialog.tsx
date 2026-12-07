import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { ALREADY_REVOKED, revokeIntegrationKeyUrl, type IntegrationKey } from './integrationKeysApi';

interface RevokeIntegrationKeyDialogProps {
  integrationKey: IntegrationKey;
  onClose: () => void;
  onRevoked: () => void;
  /** Revoked meanwhile by someone else: the dialog closes and the list reloads. */
  onAlreadyRevoked: () => void;
}

/** Integration keys → Revoke (spec 0023, AC-2): confirms by name; no code is asked, revoking only removes access. */
export function RevokeIntegrationKeyDialog({ integrationKey, onClose, onRevoked, onAlreadyRevoked }: RevokeIntegrationKeyDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [revoking, setRevoking] = useState(false);
  const [serverError, setServerError] = useState(0);
  const inFlight = useRef(false);
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (serverError > 0) alertRef.current?.focus();
  }, [serverError]);

  async function revoke() {
    if (inFlight.current) return;
    inFlight.current = true;
    setRevoking(true);
    try {
      await api.request(revokeIntegrationKeyUrl(integrationKey.id), { method: 'POST' });
      onRevoked();
    } catch (error) {
      inFlight.current = false;
      setRevoking(false);
      if (error instanceof ApiError && error.code === ALREADY_REVOKED) onAlreadyRevoked();
      else setServerError((value) => value + 1);
    }
  }

  return (
    <Dialog title={t('integrationKeys.revokeDialog.heading')} onClose={onClose} busy={revoking}>
      {serverError > 0 && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={serverError}>
          {t('integrationKeys.revokeDialog.serverError')}
        </p>
      )}
      <p className="integration-key-revoke-body">{t('integrationKeys.revokeDialog.body', { name: integrationKey.name })}</p>
      <div className="dialog-actions">
        <button type="button" className="button-secondary" disabled={revoking} onClick={onClose}>
          {t('dialog.cancel')}
        </button>
        <button type="button" className="button-danger-solid" disabled={revoking} aria-busy={revoking || undefined} data-autofocus onClick={() => void revoke()}>
          {revoking ? t('integrationKeys.revokeDialog.revoking') : t('integrationKeys.revokeDialog.confirm')}
        </button>
      </div>
    </Dialog>
  );
}
