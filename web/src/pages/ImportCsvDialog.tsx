import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { LockIcon } from '../shell/icons';
import { IMPORT_COLUMNS, IMPORT_MAX_BYTES, importApi, importRefusalOf, type ImportRefusal, type ImportRowRefusal } from './importApi';

interface ImportCsvDialogProps {
  positionId: string;
  positionBusinessId: string;
  onClose: () => void;
  /** Imported: how many candidates were created, each with an application in Screening. */
  onDone: (created: number) => void;
}

/**
 * Import candidates from CSV (spec 0022): what an import does, the columns with their rules, the file, the required
 * confirmation and the notice. A file over 1 MB is refused here before sending. A refusal keeps the dialog open: one
 * message for the file, or the list of refused rows (announced and focused; the file field is cleared so the corrected
 * file is chosen again, the confirmation is kept). Nothing in it shows a value of the file.
 */
export function ImportCsvDialog({ positionId, positionBusinessId, onClose, onDone }: ImportCsvDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const ids = useId();
  const [file, setFile] = useState<File>();
  const [confirmed, setConfirmed] = useState(false);
  const [importing, setImporting] = useState(false);
  const [refusal, setRefusal] = useState<{ value: ImportRefusal; at: number }>();
  const inFlight = useRef(false);
  const stamp = useRef(0);
  const alertRef = useRef<HTMLDivElement>(null);
  const fileRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  const ready = file !== undefined && confirmed;

  function refuse(value: ImportRefusal) {
    setRefusal({ value, at: ++stamp.current });
  }

  function clearFile() {
    setFile(undefined);
    if (fileRef.current) fileRef.current.value = '';
  }

  function choose(chosen: File | undefined) {
    setRefusal(undefined);
    if (chosen && chosen.size > IMPORT_MAX_BYTES) {
      clearFile();
      refuse({ kind: 'file', code: 'too-large' });
      return;
    }
    setFile(chosen);
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (inFlight.current || !file || !confirmed) return;
    inFlight.current = true;
    setRefusal(undefined);
    setImporting(true);
    try {
      const created = await importApi.importCandidates(api, positionId, file, confirmed);
      onDone(created);
    } catch (error) {
      const value = importRefusalOf(error);
      // The corrected file is chosen again: a refused one is never sent twice by mistake.
      if (value.kind === 'rows' || value.kind === 'file') clearFile();
      refuse(value);
      inFlight.current = false;
      setImporting(false);
    }
  }

  const rowLine = (item: ImportRowRefusal) => {
    const reason = t(`import.reason.${item.reason}`);
    return item.column ? t('import.refusedLine', { row: item.row, column: item.column, reason }) : t('import.refusedRow', { row: item.row, reason });
  };

  const fileText = (value: Extract<ImportRefusal, { kind: 'file' }>) =>
    value.code === 'too-many-applications'
      ? t('import.refusal.too-many-applications', { count: value.placesLeft ?? 0 })
      : t(`import.refusal.${value.code}`, { row: value.row ?? '' });

  return (
    <Dialog title={t('import.title', { businessId: positionBusinessId })} onClose={onClose} busy={importing}>
      <form noValidate className="dialog-form import-form" onSubmit={(event) => void submit(event)}>
        <p>{t('import.what')}</p>
        <h3 className="import-columns-title" id={`${ids}-columns`}>
          {t('import.columns')}
        </h3>
        <ul className="import-columns" aria-labelledby={`${ids}-columns`}>
          {IMPORT_COLUMNS.map((key) => (
            <li key={key}>
              <code>{key}</code> — {t(`import.column.${key}`)}
            </li>
          ))}
        </ul>
        <p>{t('import.dates')}</p>
        <p>{t('import.limits')}</p>
        <div className="form-field">
          <label htmlFor={`${ids}-file`}>{t('import.file')}</label>
          <input
            id={`${ids}-file`}
            ref={fileRef}
            type="file"
            accept=".csv,text/csv"
            disabled={importing}
            data-autofocus
            onChange={(event) => choose(event.currentTarget.files?.[0])}
          />
        </div>
        <div className="form-field form-check">
          <input id={`${ids}-confirm`} type="checkbox" checked={confirmed} disabled={importing} onChange={(event) => setConfirmed(event.currentTarget.checked)} />
          <label htmlFor={`${ids}-confirm`}>{t('import.confirm')}</label>
        </div>
        <p className="pipeline-notice">
          <LockIcon />
          <span>{t('import.notice')}</span>
        </p>
        {refusal && (
          <div
            role="alert"
            tabIndex={-1}
            ref={alertRef}
            key={refusal.at}
            className={`form-message ${refusal.value.kind === 'forbidden' ? 'form-message-info no-permission' : 'form-message-error'} import-refused`}
          >
            {refusal.value.kind === 'rows' && (
              <>
                <p>{t('import.refused')}</p>
                <ul>
                  {refusal.value.refused.map((item) => (
                    <li key={`${item.row}-${item.column ?? ''}-${item.reason}`}>{rowLine(item)}</li>
                  ))}
                </ul>
                {refusal.value.more > 0 && <p>{t('import.more', { count: refusal.value.more })}</p>}
              </>
            )}
            {refusal.value.kind === 'file' && <p>{fileText(refusal.value)}</p>}
            {refusal.value.kind === 'forbidden' && <p>{t('import.noPermission')}</p>}
            {refusal.value.kind === 'error' && <p>{t('import.error')}</p>}
          </div>
        )}
        {!ready && (
          <p id={`${ids}-hint`} className="field-hint">
            {t('import.hint')}
          </p>
        )}
        <div className="dialog-actions">
          <button type="button" className="button-secondary" disabled={importing} onClick={onClose}>
            {t('dialog.cancel')}
          </button>
          <button
            type="submit"
            className="button-primary"
            aria-disabled={importing || !ready || undefined}
            aria-busy={importing || undefined}
            aria-describedby={ready ? undefined : `${ids}-hint`}
          >
            {importing ? t('import.importing') : t('import.submit')}
          </button>
        </div>
      </form>
    </Dialog>
  );
}
