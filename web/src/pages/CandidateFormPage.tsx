import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth, type Role } from '../auth/useAuth';
import { CANDIDATE_SOURCES, CANDIDATES_URL, managesCandidates, shiftDate, utcToday, type CandidateSource } from './candidateApi';

type FieldName = 'fullName' | 'email' | 'phone' | 'source' | 'consentStatus' | 'consentDate' | 'retentionEndsOn';
const FIELD_ORDER: FieldName[] = ['fullName', 'email', 'phone', 'source', 'consentStatus', 'consentDate', 'retentionEndsOn'];

/** Each field's text for a server validation code (spec 0010, Requirement 2); any other code is "not valid". */
const FIELD_TEXTS: Record<string, Partial<Record<FieldName, string>>> = {
  'validation.required': {
    fullName: 'candidateForm.fullNameRequired',
    source: 'candidateForm.sourceInvalid',
    consentStatus: 'candidateForm.consentInvalid',
    consentDate: 'candidateForm.dateRequired',
    retentionEndsOn: 'candidateForm.retentionRequired',
  },
  'validation.too-long': { fullName: 'candidateForm.fullNameTooLong', email: 'candidateForm.emailTooLong' },
  'validation.email': { email: 'candidateForm.emailInvalid' },
  'validation.date': { consentDate: 'candidateForm.dateInvalid', retentionEndsOn: 'candidateForm.dateInvalid' },
  'candidates.contact-required': { email: 'candidateForm.contactRequired', phone: 'candidateForm.contactRequired' },
  'candidates.phone-invalid': { phone: 'candidateForm.phoneInvalid' },
  'candidates.source-invalid': { source: 'candidateForm.sourceInvalid' },
  'candidates.consent-invalid': { consentStatus: 'candidateForm.consentInvalid' },
  'candidates.date-future': { consentDate: 'candidateForm.dateFuture' },
  'candidates.date-too-old': { consentDate: 'candidateForm.dateTooOld' },
  'candidates.date-not-allowed': { consentDate: 'candidateForm.dateNotAllowed' },
  'candidates.retention-too-soon': { retentionEndsOn: 'candidateForm.retentionTooSoon' },
  'candidates.retention-too-late': { retentionEndsOn: 'candidateForm.retentionTooLate' },
};

interface Values {
  fullName: string;
  email: string;
  phone: string;
  source: CandidateSource | '';
  consentStatus: 'Given' | 'NotGiven' | '';
  consentDate: string;
  retentionEndsOn: string;
}

type Message = { kind: 'noPermission' | 'serverError'; at: number };

/**
 * Recruiting → Candidates → New candidate (spec 0010, Requirements 1–2): full name, e-mail and/or phone,
 * source, consent (Given with its date, or Not given) and the retention end, prefilled one year from today.
 * The server checks every rule; its refusals show at their fields. Only HR records candidates.
 */
export function CandidateFormPage({ role }: { role: Role }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const navigate = useNavigate();
  const [today] = useState(utcToday);
  const [values, setValues] = useState<Values>(() => ({
    fullName: '',
    email: '',
    phone: '',
    source: '',
    consentStatus: '',
    consentDate: '',
    retentionEndsOn: shiftDate(today, { years: 1 }),
  }));
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({});
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<Message>();
  const alertRef = useRef<HTMLParagraphElement>(null);
  const formRef = useRef<HTMLFormElement>(null);
  const focusFirstError = useRef(false);
  const ids = {
    fullName: useId(),
    email: useId(),
    phone: useId(),
    source: useId(),
    consentStatus: useId(),
    consentDate: useId(),
    retentionEndsOn: useId(),
    contact: useId(),
  };

  useEffect(() => {
    if (message) alertRef.current?.focus();
  }, [message]);

  useEffect(() => {
    if (!focusFirstError.current) return;
    focusFirstError.current = false;
    const first = FIELD_ORDER.find((name) => errors[name]);
    if (first) formRef.current?.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
  }, [errors]);

  if (!managesCandidates(role)) {
    return (
      <section aria-labelledby="candidate-form-heading" className="page candidate-form-page">
        <h2 id="candidate-form-heading">{t('candidateForm.heading')}</h2>
        <div role="status" className="page-status">
          <p className="no-permission state-card state-card-tinted">{t('candidateForm.noPermission')}</p>
        </div>
      </section>
    );
  }

  async function save(event: FormEvent) {
    event.preventDefault();
    setSaving(true);
    const body = {
      fullName: values.fullName,
      email: values.email.trim() === '' ? null : values.email,
      phone: values.phone.trim() === '' ? null : values.phone,
      source: values.source || null,
      consentStatus: values.consentStatus || null,
      consentDate: values.consentStatus === 'Given' && values.consentDate ? values.consentDate : null,
      retentionEndsOn: values.retentionEndsOn || null,
    };
    try {
      const created = await api.request<{ id: string }>(CANDIDATES_URL, { method: 'POST', body });
      navigate(`/candidates/${created.id}`);
    } catch (error) {
      if (error instanceof ApiError && error.status === 400 && Object.keys(error.errors).length > 0) {
        const found: Partial<Record<FieldName, string>> = {};
        for (const name of FIELD_ORDER) {
          const code = error.errors[name]?.[0];
          if (code) found[name] = FIELD_TEXTS[code]?.[name] ?? 'candidateForm.invalid';
        }
        focusFirstError.current = true;
        setErrors(found);
        setMessage(undefined);
      } else {
        setMessage({ kind: error instanceof ApiError && error.status === 403 ? 'noPermission' : 'serverError', at: Date.now() });
      }
      setSaving(false);
    }
  }

  const set = (name: FieldName) => (event: { target: { value: string } }) => setValues((previous) => ({ ...previous, [name]: event.target.value }));
  const describedBy = (name: FieldName, ...hints: string[]) => [...hints, errors[name] ? `${ids[name]}-error` : null].filter(Boolean).join(' ') || undefined;
  const control = (name: Exclude<FieldName, 'consentStatus'>) => ({
    id: ids[name],
    name,
    value: values[name],
    onChange: set(name),
    'aria-invalid': errors[name] ? true : undefined,
  });

  return (
    <section aria-labelledby="candidate-form-heading" className="page candidate-form-page">
      <p className="back-link">
        <Link to="/candidates">{t('candidateForm.back')}</Link>
      </p>
      <h2 id="candidate-form-heading">{t('candidateForm.heading')}</h2>
      {message && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={message.at}>
          {t(`candidateForm.${message.kind}`)}
        </p>
      )}
      <form ref={formRef} className="card form-card candidate-form" noValidate onSubmit={(event) => void save(event)}>
        <FormField id={ids.fullName} label={t('candidateForm.fullName')} error={errors.fullName && t(errors.fullName)}>
          <input {...control('fullName')} type="text" autoComplete="off" aria-describedby={describedBy('fullName')} />
        </FormField>
        <p id={ids.contact} className="field-hint candidate-contact-hint">
          {t('candidateForm.contactHint')}
        </p>
        <div className="candidate-contact-fields">
          <FormField id={ids.email} label={t('candidateForm.email')} error={errors.email && t(errors.email)}>
            <input {...control('email')} type="email" autoComplete="off" aria-describedby={describedBy('email', ids.contact)} />
          </FormField>
          <FormField id={ids.phone} label={t('candidateForm.phone')} hint={t('candidateForm.phoneHint')} error={errors.phone && t(errors.phone)}>
            <input {...control('phone')} type="tel" autoComplete="off" aria-describedby={describedBy('phone', ids.contact, `${ids.phone}-hint`)} />
          </FormField>
        </div>
        <FormField id={ids.source} label={t('candidateForm.source')} error={errors.source && t(errors.source)}>
          <select {...control('source')} aria-describedby={describedBy('source')}>
            <option value="">{t('candidateForm.sourceChoose')}</option>
            {CANDIDATE_SOURCES.map((source) => (
              <option key={source} value={source}>
                {t(`candidateSource.${source}`)}
              </option>
            ))}
          </select>
        </FormField>
        <fieldset className="choice-field" aria-describedby={errors.consentStatus ? `${ids.consentStatus}-error` : undefined}>
          <legend>{t('candidateForm.consent')}</legend>
          <div className="radio-row">
            {(['Given', 'NotGiven'] as const).map((status) => (
              <label key={status} className="radio-option">
                <input
                  type="radio"
                  name="consentStatus"
                  value={status}
                  checked={values.consentStatus === status}
                  aria-invalid={errors.consentStatus ? true : undefined}
                  onChange={() => setValues((previous) => ({ ...previous, consentStatus: status }))}
                />
                {t(`consentStatus.${status}`)}
              </label>
            ))}
          </div>
          {errors.consentStatus && (
            <p id={`${ids.consentStatus}-error`} className="field-error">
              {t(errors.consentStatus)}
            </p>
          )}
        </fieldset>
        {values.consentStatus === 'Given' && (
          <FormField id={ids.consentDate} label={t('candidateForm.consentDate')} hint={t('candidateForm.consentDateHint')} error={errors.consentDate && t(errors.consentDate)}>
            <input
              {...control('consentDate')}
              type="date"
              min={shiftDate(today, { years: -2 })}
              max={today}
              aria-describedby={describedBy('consentDate', `${ids.consentDate}-hint`)}
            />
          </FormField>
        )}
        <FormField id={ids.retentionEndsOn} label={t('candidateForm.retentionEndsOn')} hint={t('candidateForm.retentionHint')} error={errors.retentionEndsOn && t(errors.retentionEndsOn)}>
          <input
            {...control('retentionEndsOn')}
            type="date"
            min={shiftDate(today, { days: 1 })}
            max={shiftDate(today, { years: 2 })}
            aria-describedby={describedBy('retentionEndsOn', `${ids.retentionEndsOn}-hint`)}
          />
        </FormField>
        <div className="form-actions">
          <Link to="/candidates" className="button-secondary">
            {t('candidateForm.cancel')}
          </Link>
          <button type="submit" className="button-primary button-inline" disabled={saving} aria-busy={saving || undefined}>
            {saving ? t('candidateForm.saving') : t('candidateForm.save')}
          </button>
        </div>
      </form>
    </section>
  );
}

/** A label, the control, its hint and its error; the control carries the ids (aria-describedby), as on New position. */
function FormField({ id, label, hint, error, children }: { id: string; label: string; hint?: string; error?: string; children: ReactNode }) {
  return (
    <div className="form-field">
      <label htmlFor={id}>{label}</label>
      {children}
      {hint && (
        <p id={`${id}-hint`} className="field-hint">
          {hint}
        </p>
      )}
      {error && (
        <p id={`${id}-error`} className="field-error">
          {error}
        </p>
      )}
    </div>
  );
}
