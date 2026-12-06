import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { saveFile } from './cvApi';
import { exportApi, SEPARATORS, separatorFor, type Separator } from './exportApi';
import { LockIcon } from '../shell/icons';

interface ExportCsvDialogProps {
  positionId: string;
  onClose: () => void;
  /** Saved: how many rows the file holds and how many were left out for retention. */
  onDone: (rows: number, leftOut: number) => void;
}

type Refusal = 'error' | 'forbidden' | 'not-found';

const REFUSAL_TEXTS: Record<Refusal, string> = {
  error: 'export.error',
  forbidden: 'export.noPermission',
  'not-found': 'pipeline.notFound',
};

/**
 * Export applications as CSV (spec 0021): what the file holds and leaves out, the notice that the file leaves the
 * system's rules and that the export is recorded, and the separator, preselected by the UI language. The file is
 * saved only once the server has answered it (the export is then recorded); a refusal keeps the dialog open.
 */
export function ExportCsvDialog({ positionId, onClose, onDone }: ExportCsvDialogProps) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const [separator, setSeparator] = useState<Separator>(() => separatorFor(i18n.language));
  const [exporting, setExporting] = useState(false);
  const [refusal, setRefusal] = useState<{ kind: Refusal; at: number }>();
  const inFlight = useRef(false);
  const stamp = useRef(0);
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (inFlight.current) return;
    inFlight.current = true;
    setRefusal(undefined);
    setExporting(true);
    try {
      const file = await exportApi.exportApplications(api, positionId, separator);
      saveFile(file.blob, file.fileName);
      onDone(file.rows, file.leftOut);
    } catch (error) {
      const kind: Refusal = error instanceof ApiError && error.status === 403 ? 'forbidden' : error instanceof ApiError && error.status === 404 ? 'not-found' : 'error';
      setRefusal({ kind, at: ++stamp.current });
      inFlight.current = false;
      setExporting(false);
    }
  }

  return (
    <Dialog title={t('export.title')} onClose={onClose} busy={exporting}>
      <form noValidate className="dialog-form export-form" onSubmit={(event) => void submit(event)}>
        <p>{t('export.holds')}</p>
        <p>{t('export.retention')}</p>
        <p className="pipeline-notice">
          <LockIcon />
          <span>{t('export.notice')}</span>
        </p>
        <fieldset className="choice-field">
          <legend>{t('export.separator')}</legend>
          <div className="reason-options">
            {SEPARATORS.map((value) => (
              <label key={value} className="radio-option">
                <input
                  type="radio"
                  name="separator"
                  value={value}
                  checked={separator === value}
                  disabled={exporting}
                  data-autofocus={separator === value ? true : undefined}
                  onChange={() => setSeparator(value)}
                />
                {t(value === 'Comma' ? 'export.comma' : 'export.semicolon')}
              </label>
            ))}
          </div>
        </fieldset>
        {refusal && (
          <p
            role="alert"
            tabIndex={-1}
            ref={alertRef}
            key={refusal.at}
            className={`form-message ${refusal.kind === 'error' ? 'form-message-error' : 'form-message-info'}${refusal.kind === 'forbidden' ? ' no-permission' : ''}`}
          >
            {t(REFUSAL_TEXTS[refusal.kind])}
          </p>
        )}
        <div className="dialog-actions">
          <button type="button" className="button-secondary" disabled={exporting} onClick={onClose}>
            {t('dialog.cancel')}
          </button>
          <button type="submit" className="button-primary" aria-disabled={exporting || undefined} aria-busy={exporting || undefined}>
            {exporting ? t('export.exporting') : t('export.submit')}
          </button>
        </div>
      </form>
    </Dialog>
  );
}
