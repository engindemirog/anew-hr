import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { POSITIONS_URL, type PositionDetails } from './positionBadges';

export type StatusChange = 'open' | 'close' | 'reopen';

type Refusal = 'postingTextRequired' | 'changed' | 'serverError';

/** Refusals the dialog explains (spec 0008, Requirements 5–7); any other answer is a server error. */
const REFUSALS: Record<string, Refusal> = {
  'positions.posting-text-required': 'postingTextRequired',
  'positions.changed': 'changed',
  'positions.transition': 'changed',
  'not-found': 'changed',
};

interface PositionStatusDialogProps {
  position: PositionDetails;
  change: StatusChange;
  onClose: () => void;
  /** The change was saved. */
  onDone: (change: StatusChange) => void;
  /** The view was outdated: close and load the position again. */
  onReload: () => void;
}

/**
 * Confirms opening, closing or reopening a position (spec 0008, Requirement 6), naming it and what
 * the change does. It sends the version the screen was loaded with; a refusal stays in the dialog.
 */
export function PositionStatusDialog({ position, change, onClose, onDone, onReload }: PositionStatusDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [saving, setSaving] = useState(false);
  const [refusal, setRefusal] = useState<{ kind: Refusal; at: number }>();
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  async function confirm() {
    setSaving(true);
    try {
      await api.request(`${POSITIONS_URL}/${encodeURIComponent(position.id)}/${change}`, { method: 'POST', body: { version: position.version } });
      onDone(change);
    } catch (error) {
      const code = error instanceof ApiError ? error.code : undefined;
      setRefusal({ kind: (code && REFUSALS[code]) || 'serverError', at: Date.now() });
      setSaving(false);
    }
  }

  const body = change === 'close' && position.status === 'Draft' ? 'bodyDraft' : 'body';
  const settled = refusal?.kind === 'changed' || refusal?.kind === 'postingTextRequired';
  return (
    <Dialog title={t(`positionDialog.${change}.title`, { businessId: position.businessId })} onClose={onClose} busy={saving}>
      <p>{t(`positionDialog.${change}.${body}`, { title: position.title })}</p>
      {refusal && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
          {t(`positionDialog.${refusal.kind}`)}
        </p>
      )}
      <div className="dialog-actions">
        <button type="button" className="button-secondary" disabled={saving} onClick={onClose}>
          {t('dialog.cancel')}
        </button>
        {refusal?.kind === 'changed' && (
          <button type="button" className="button-primary" onClick={onReload}>
            {t('positionDialog.reload')}
          </button>
        )}
        {!settled && (
          <button type="button" className="button-primary" disabled={saving} aria-busy={saving || undefined} data-autofocus onClick={() => void confirm()}>
            {saving ? t('positionDialog.saving') : t(`positionDetails.${change}`)}
          </button>
        )}
      </div>
    </Dialog>
  );
}
