import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation, useNavigate } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Field } from './Field';
import { SET_PASSWORD_URL } from './userBadges';

const FIELDS = ['password', 'repeatPassword'] as const;
type FieldName = (typeof FIELDS)[number];

/** The link's secret, from the fragment (#t=…), which the browser never sends to a server (spec 0005, AC-11). */
function tokenOf(hash: string): string {
  return new URLSearchParams(hash.replace(/^#/, '')).get('t') ?? '';
}

/** Set your password (spec 0005, Requirement 3): the invited person's own password, through their link. */
export function SetPasswordPage() {
  const { t } = useTranslation();
  const { api, accountReady } = useAuth();
  const location = useLocation();
  const navigate = useNavigate();
  const [token] = useState(() => tokenOf(location.hash));
  const [invalid, setInvalid] = useState(token === '');
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({});
  const [saving, setSaving] = useState(false);
  const [failures, setFailures] = useState(0);
  const inputs = useRef<Partial<Record<FieldName, HTMLInputElement | null>>>({});
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    // The secret leaves the address bar and the history entry once it is read.
    if (location.hash && typeof window !== 'undefined' && window.location.hash) {
      window.history.replaceState(window.history.state, '', window.location.pathname);
    }
  }, [location.hash]);

  useEffect(() => {
    if (failures > 0 || invalid) alertRef.current?.focus();
  }, [failures, invalid]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const body = { token, password: String(data.get('password') ?? ''), repeatPassword: String(data.get('repeatPassword') ?? '') };
    const local: Partial<Record<FieldName, string>> = {};
    if (body.password !== body.repeatPassword) local.repeatPassword = 'validation.passwords-differ';
    if (body.password.length < 12 || body.password.length > 128) local.password = 'validation.password-length';
    if (Object.keys(local).length > 0) {
      setErrors(local);
      const first = FIELDS.find((f) => local[f]);
      if (first) queueMicrotask(() => inputs.current[first]?.focus());
      return;
    }
    setSaving(true);
    try {
      await api.request(SET_PASSWORD_URL, { method: 'POST', body });
      accountReady();
      navigate('/sign-in', { replace: true });
    } catch (error) {
      setSaving(false);
      if (error instanceof ApiError && error.status === 400 && !error.errors.token) {
        const next = Object.fromEntries(FIELDS.filter((f) => error.errors[f]?.length).map((f) => [f, error.errors[f][0]]));
        setErrors(next);
        const first = FIELDS.find((f) => next[f]);
        if (first) queueMicrotask(() => inputs.current[first]?.focus());
      } else if (error instanceof ApiError && (error.code === 'setup-link.invalid' || error.status === 400)) {
        setInvalid(true);
      } else {
        setErrors({});
        setFailures((value) => value + 1);
      }
    }
  }

  return (
    <section aria-labelledby="set-password-heading" className="page set-password-page">
      <h2 id="set-password-heading">{t('setPassword.heading')}</h2>
      {invalid ? (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error">
          {t('setPassword.invalid')}
        </p>
      ) : (
        <>
          <p className="page-intro">{t('setPassword.intro')}</p>
          {failures > 0 && (
            <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error">
              {t('setPassword.serverError')}
            </p>
          )}
          <form noValidate onSubmit={(event) => void submit(event)} aria-busy={saving} className="setup-form">
            <Field ref={(el) => { inputs.current.password = el; }} name="password" type="password" label={t('setPassword.password')} autoComplete="new-password" hint={t('setup.passwordHint')} error={errors.password} />
            <Field ref={(el) => { inputs.current.repeatPassword = el; }} name="repeatPassword" type="password" label={t('setPassword.repeat')} autoComplete="new-password" error={errors.repeatPassword} />
            <button type="submit" disabled={saving} aria-busy={saving || undefined} className="button-primary">
              {saving ? t('setPassword.saving') : t('setPassword.submit')}
            </button>
          </form>
        </>
      )}
    </section>
  );
}
