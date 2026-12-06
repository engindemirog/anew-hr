import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { cvApi, type CandidateCv } from './cvApi';

type Refusal = 'changed' | 'notFound' | 'serverError';

interface RemoveCvDialogProps {
  candidateId: string;
  businessId: string;
  cvId: string;
  onClose: () => void;
  onRemoved: (next: CandidateCv) => void;
  onReload: () => void;
}

/**
 * Remove a CV (spec 0015, Requirement 6): names the candidate by business id and says the file and its evidence text
 * are deleted. It sends the id of the CV the card showed; one replaced or removed meanwhile is refused, with Reload.
 * The busy button keeps focus (aria-disabled, guarded while the request is in flight).
 */
export function RemoveCvDialog({ candidateId, businessId, cvId, onClose, onRemoved, onReload }: RemoveCvDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [removing, setRemoving] = useState(false);
  const inFlight = useRef(false);
  const [refusal, setRefusal] = useState<{ kind: Refusal; at: number }>();
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  async function confirm() {
    if (inFlight.current) return;
    inFlight.current = true;
    setRemoving(true);
    try {
      onRemoved(await cvApi.remove(api, candidateId, cvId));
    } catch (error) {
      const code = error instanceof ApiError ? error.code : undefined;
      const kind: Refusal = code === 'cvs.changed' ? 'changed' : code === 'not-found' ? 'notFound' : 'serverError';
      setRefusal((previous) => ({ kind, at: (previous?.at ?? 0) + 1 }));
      setRemoving(false);
    } finally {
      inFlight.current = false;
    }
  }

  const settled = refusal && refusal.kind !== 'serverError';
  return (
    <Dialog title={t('cv.remove.title')} onClose={onClose} busy={removing}>
      <p className="remove-criterion-body">{t('cv.remove.body', { businessId })}</p>
      {refusal && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
          {t(`cv.remove.${refusal.kind}`)}
        </p>
      )}
      <div className="dialog-actions">
        <button type="button" className="button-secondary" aria-disabled={removing || undefined} onClick={() => !removing && onClose()}>
          {t('dialog.cancel')}
        </button>
        {settled && (
          <button type="button" className="button-primary" onClick={onReload}>
            {t('cv.reload')}
          </button>
        )}
        {!settled && (
          <button
            type="button"
            className="button-danger-solid"
            aria-disabled={removing || undefined}
            aria-busy={removing || undefined}
            data-autofocus
            onClick={() => void confirm()}
          >
            {removing ? t('cv.remove.removing') : t('cv.remove.confirm')}
          </button>
        )}
      </div>
    </Dialog>
  );
}
