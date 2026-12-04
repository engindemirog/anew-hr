import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth, type SignInNotice } from '../auth/useAuth';
import { Field } from './Field';

type Failure = 'invalid-credentials' | 'locked' | 'server' | undefined;

/** Spec 0002, Requirements 2–3. */
export function SignInPage({ notice }: { notice: SignInNotice }) {
  const { t } = useTranslation();
  const { signIn } = useAuth();
  const [errors, setErrors] = useState<{ email?: string; password?: string }>({});
  const [failure, setFailure] = useState<Failure>();
  const [submitting, setSubmitting] = useState(false);
  const emailRef = useRef<HTMLInputElement>(null);
  const passwordRef = useRef<HTMLInputElement>(null);
  const alertRef = useRef<HTMLParagraphElement>(null);
  const [failures, setFailures] = useState(0);

  // After a refused submit, focus goes to the message once it is on screen (AC-10).
  useEffect(() => {
    if (failures > 0) alertRef.current?.focus();
  }, [failures]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    setSubmitting(true);
    setFailure(undefined);
    try {
      await signIn(String(data.get('email') ?? ''), String(data.get('password') ?? ''));
    } catch (error) {
      setSubmitting(false);
      if (error instanceof ApiError && error.status === 400) {
        const next = { email: error.errors.email?.[0], password: error.errors.password?.[0] };
        setErrors(next);
        queueMicrotask(() => (next.email ? emailRef : passwordRef).current?.focus());
        return;
      }
      setErrors({});
      setFailure(
        error instanceof ApiError && error.status === 423 ? 'locked' : error instanceof ApiError && error.status === 401 ? 'invalid-credentials' : 'server',
      );
      setFailures((value) => value + 1);
    }
  }

  return (
    <section aria-labelledby="sign-in-heading" className="page sign-in-page">
      <h2 id="sign-in-heading">{t('signIn.heading')}</h2>
      {notice && !failure && (
        <p role="status" className="form-message form-message-info">
          {notice === 'setup-done' ? t('signIn.setupDone') : notice === 'account-ready' ? t('signIn.accountReady') : t('signIn.sessionEnded')}
        </p>
      )}
      {failure && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error">
          {failure === 'locked' ? t('signIn.locked') : failure === 'invalid-credentials' ? t('signIn.invalidCredentials') : t('signIn.serverError')}
        </p>
      )}
      <form noValidate onSubmit={(event) => void submit(event)} aria-busy={submitting} className="sign-in-form">
        <Field ref={emailRef} name="email" type="email" label={t('signIn.email')} autoComplete="username" error={errors.email} />
        <Field ref={passwordRef} name="password" type="password" label={t('signIn.password')} autoComplete="current-password" error={errors.password} />
        <button type="submit" disabled={submitting} aria-busy={submitting || undefined} className="button-primary">
          {submitting ? t('signIn.submitting') : t('signIn.submit')}
        </button>
      </form>
    </section>
  );
}
