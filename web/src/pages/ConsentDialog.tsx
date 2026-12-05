import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { candidateApi, formatDate, NEXT_CONSENT, shiftDate, utcToday, type CandidateDetails } from './candidateApi';

type Refusal = 'changed' | 'transition' | 'serverError';

/** The date field's text for a server code (spec 0010, Requirement 5). */
const DATE_TEXTS: Record<string, string> = {
  'validation.required': 'consentDialog.dateRequired',
  'validation.date': 'consentDialog.dateInvalid',
  'candidates.date-future': 'consentDialog.dateFuture',
  'candidates.date-too-old': 'consentDialog.dateTooOld',
  'candidates.consent-date-order': 'consentDialog.dateOrder',
};

const REFUSALS: Record<string, Refusal> = {
  'candidates.changed': 'changed',
  'candidates.consent-transition': 'transition',
  'not-found': 'changed',
};

interface ConsentDialogProps {
  candidate: CandidateDetails;
  onClose: () => void;
  /** The change was saved: the candidate as it is now. */
  onDone: (candidate: CandidateDetails) => void;
  /** The view was outdated: close and load the candidate again. */
  onReload: () => void;
}

/**
 * Record consent change (spec 0010, Requirement 5): offers only the change the current status allows, with
 * its date. It sends the version the record was loaded with; a refusal stays in the dialog.
 */
export function ConsentDialog({ candidate, onClose, onDone, onReload }: ConsentDialogProps) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const dateId = useId();
  const [today] = useState(utcToday);
  const [date, setDate] = useState('');
  const [dateError, setDateError] = useState<{ code: string; at: number }>();
  const [saving, setSaving] = useState(false);
  const [refusal, setRefusal] = useState<{ kind: Refusal; at: number }>();
  const alertRef = useRef<HTMLParagraphElement>(null);
  const dateRef = useRef<HTMLInputElement>(null);
  const next = NEXT_CONSENT[candidate.consentStatus];

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  // After the render that shows the error, so the field is announced with it (review round 1, Low-2); a new
  // object each refusal, so the same error again still moves focus back.
  useEffect(() => {
    if (dateError) dateRef.current?.focus();
  }, [dateError]);

  async function save(event: FormEvent) {
    event.preventDefault();
    setSaving(true);
    try {
      onDone(await candidateApi.recordConsent(api, candidate, next, date));
    } catch (error) {
      const code = error instanceof ApiError ? (error.errors.date?.[0] ?? error.code) : undefined;
      if (code && DATE_TEXTS[code]) {
        setDateError({ code, at: Date.now() });
        setRefusal(undefined);
      } else {
        setRefusal({ kind: (code && REFUSALS[code]) || 'serverError', at: Date.now() });
      }
      setSaving(false);
    }
  }

  const earliest = shiftDate(today, { years: -2 });
  const min = candidate.consentDate && candidate.consentDate > earliest ? candidate.consentDate : earliest;
  const settled = refusal?.kind === 'changed' || refusal?.kind === 'transition';
  const hint = candidate.consentDate ? t('consentDialog.dateHint', { date: formatDate(candidate.consentDate, i18n.language) }) : t('consentDialog.dateHintFirst');
  return (
    <Dialog title={t('consentDialog.title', { businessId: candidate.businessId })} onClose={onClose} busy={saving}>
      <form noValidate className="dialog-form" onSubmit={(event) => void save(event)}>
        <p>{t('consentDialog.body', { from: t(`consentStatus.${candidate.consentStatus}`), to: t(`consentStatus.${next}`) })}</p>
        {!settled && (
          <div className="form-field">
            <label htmlFor={dateId}>{t(next === 'Withdrawn' ? 'consentDialog.dateWithdrawn' : 'consentDialog.dateGiven')}</label>
            <input
              ref={dateRef}
              id={dateId}
              name="date"
              type="date"
              min={min}
              max={today}
              value={date}
              data-autofocus
              aria-invalid={dateError ? true : undefined}
              aria-describedby={[`${dateId}-hint`, dateError ? `${dateId}-error` : null].filter(Boolean).join(' ')}
              onChange={(event) => setDate(event.target.value)}
            />
            <p id={`${dateId}-hint`} className="field-hint">
              {hint}
            </p>
            {dateError && (
              <p id={`${dateId}-error`} className="field-error">
                {t(DATE_TEXTS[dateError.code])}
              </p>
            )}
          </div>
        )}
        {refusal && (
          <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
            {t(`consentDialog.${refusal.kind}`)}
          </p>
        )}
        <div className="dialog-actions">
          <button type="button" className="button-secondary" disabled={saving} onClick={onClose}>
            {t('dialog.cancel')}
          </button>
          {settled ? (
            <button type="button" className="button-primary" onClick={onReload}>
              {t('consentDialog.reload')}
            </button>
          ) : (
            <button type="submit" className="button-primary" disabled={saving} aria-busy={saving || undefined}>
              {saving ? t('consentDialog.saving') : t('consentDialog.save')}
            </button>
          )}
        </div>
      </form>
    </Dialog>
  );
}
