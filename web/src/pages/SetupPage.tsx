import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { SETUP_URL } from '../auth/AuthProvider';
import { useAuth } from '../auth/useAuth';
import { Field } from './Field';

const FIELDS = ['organizationName', 'fullName', 'email', 'password'] as const;
type FieldName = (typeof FIELDS)[number];

/** Spec 0002, Requirement 1: the one-time setup of a fresh installation. */
export function SetupPage() {
  const { t } = useTranslation();
  const { api, setupCompleted, retry } = useAuth();
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({});
  const [submitting, setSubmitting] = useState(false);
  const [serverError, setServerError] = useState(false);
  const inputs = useRef<Partial<Record<FieldName, HTMLInputElement | null>>>({});
  const alertRef = useRef<HTMLParagraphElement>(null);
  const [failures, setFailures] = useState(0);

  // After a server error, focus goes to the message once it is on screen (AC-10).
  useEffect(() => {
    if (failures > 0) alertRef.current?.focus();
  }, [failures]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const body = Object.fromEntries(FIELDS.map((f) => [f, String(data.get(f) ?? '')]));
    setSubmitting(true);
    setServerError(false);
    try {
      await api.request(SETUP_URL, { method: 'POST', body });
      setupCompleted();
    } catch (error) {
      setSubmitting(false);
      if (error instanceof ApiError && error.status === 400) {
        const next = Object.fromEntries(FIELDS.filter((f) => error.errors[f]?.length).map((f) => [f, error.errors[f][0]]));
        setErrors(next);
        const first = FIELDS.find((f) => next[f]);
        if (first) queueMicrotask(() => inputs.current[first]?.focus());
      } else if (error instanceof ApiError && error.status === 409) {
        retry(); // set up already, by someone else: re-check, which opens Sign in
      } else {
        setErrors({});
        setServerError(true);
        setFailures((value) => value + 1);
      }
    }
  }

  return (
    <section aria-labelledby="setup-heading" className="page setup-page">
      <h2 id="setup-heading">{t('setup.heading')}</h2>
      <p className="page-intro">{t('setup.intro')}</p>
      {serverError && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error">
          {t('setup.serverError')}
        </p>
      )}
      <form noValidate onSubmit={(event) => void submit(event)} aria-busy={submitting} className="setup-form">
        <Field ref={(el) => { inputs.current.organizationName = el; }} name="organizationName" label={t('setup.organizationName')} autoComplete="organization" error={errors.organizationName} />
        <Field ref={(el) => { inputs.current.fullName = el; }} name="fullName" label={t('setup.fullName')} autoComplete="name" error={errors.fullName} />
        <Field ref={(el) => { inputs.current.email = el; }} name="email" type="email" label={t('setup.email')} autoComplete="email" error={errors.email} />
        <Field ref={(el) => { inputs.current.password = el; }} name="password" type="password" label={t('setup.password')} autoComplete="new-password" hint={t('setup.passwordHint')} error={errors.password} />
        <button type="submit" disabled={submitting} aria-busy={submitting || undefined} className="button-primary">
          {submitting ? t('setup.submitting') : t('setup.submit')}
        </button>
      </form>
    </section>
  );
}
