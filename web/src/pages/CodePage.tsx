import { forwardRef, useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';

/** Why a code was refused: the shared messages of the code step, enrolment and switching off. */
export type CodeFailure = 'invalid-code' | 'required' | 'locked' | 'server';

/** Maps an API refusal of a code to its message; the locked text is spec 0002's (AC-6). */
export function codeFailureOf(error: unknown): CodeFailure {
  if (!(error instanceof ApiError)) return 'server';
  if (error.status === 423) return 'locked';
  if (error.status === 400) return 'required';
  if (error.code === 'auth.invalid-code') return 'invalid-code';
  return 'server';
}

export function CodeFailureMessage({ failure, focusKey }: { failure: CodeFailure | undefined; focusKey: number }) {
  const { t } = useTranslation();
  const ref = useRef<HTMLParagraphElement>(null);
  // After a refused submit, focus goes to the message so it is read out (AC-9).
  useEffect(() => {
    if (focusKey > 0) ref.current?.focus();
  }, [focusKey]);
  if (!failure) return null;
  const text = {
    'invalid-code': t('secondFactor.invalidCode'),
    required: t('secondFactor.codeRequired'),
    locked: t('signIn.locked'),
    server: t('secondFactor.serverError'),
  }[failure];
  return (
    <p role="alert" tabIndex={-1} ref={ref} className="form-message form-message-error">
      {text}
    </p>
  );
}

interface CodeFieldProps {
  label: string;
  hint?: string;
  invalid?: boolean;
}

/** The one-time-code field: labelled, digits only, and open to the browser's one-time-code autofill (AC-9). */
export const CodeField = forwardRef<HTMLInputElement, CodeFieldProps>(function CodeField({ label, hint, invalid }, ref) {
  const id = useId();
  return (
    <div className="form-field code-field">
      <label htmlFor={id}>{label}</label>
      <input
        ref={ref}
        id={id}
        name="code"
        type="text"
        inputMode="numeric"
        pattern="[0-9]*"
        maxLength={6}
        autoComplete="one-time-code"
        aria-invalid={invalid ? true : undefined}
        aria-describedby={hint ? `${id}-hint` : undefined}
        onInput={(event) => {
          // Digits only: anything else typed or pasted is dropped.
          const input = event.currentTarget;
          input.value = input.value.replace(/\D/g, '').slice(0, 6);
        }}
      />
      {hint && (
        <p id={`${id}-hint`} className="field-hint">
          {hint}
        </p>
      )}
    </div>
  );
});

/** Spec 0004, Requirement 1: the code step after the password, with a recovery code as the way back in. */
export function CodePage() {
  const { t } = useTranslation();
  const { verifySecondFactor, signOut } = useAuth();
  const [mode, setMode] = useState<'code' | 'recovery'>('code');
  const [failure, setFailure] = useState<CodeFailure>();
  const [failures, setFailures] = useState(0);
  const [submitting, setSubmitting] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const value = String(new FormData(event.currentTarget).get(mode === 'code' ? 'code' : 'recoveryCode') ?? '').trim();
    if (!value) {
      setFailure('required');
      setFailures((n) => n + 1);
      return;
    }
    setSubmitting(true);
    setFailure(undefined);
    try {
      await verifySecondFactor(mode === 'code' ? { code: value } : { recoveryCode: value });
    } catch (error) {
      setSubmitting(false);
      setFailure(codeFailureOf(error));
      setFailures((n) => n + 1);
    }
  }

  function switchMode() {
    setMode((current) => (current === 'code' ? 'recovery' : 'code'));
    setFailure(undefined);
    queueMicrotask(() => inputRef.current?.focus());
  }

  return (
    <section aria-labelledby="code-heading" className="page code-page">
      <h2 id="code-heading">{t('secondFactor.code.heading')}</h2>
      <p className="page-intro">{mode === 'code' ? t('secondFactor.code.intro') : t('secondFactor.code.recoveryIntro')}</p>
      <CodeFailureMessage failure={failure} focusKey={failures} />
      <form noValidate onSubmit={(event) => void submit(event)} aria-busy={submitting} className="code-form">
        {mode === 'code' ? (
          <CodeField ref={inputRef} label={t('secondFactor.codeLabel')} invalid={failure === 'invalid-code' || failure === 'required'} />
        ) : (
          <RecoveryCodeField ref={inputRef} label={t('secondFactor.code.recoveryLabel')} invalid={failure === 'invalid-code' || failure === 'required'} />
        )}
        <button type="submit" disabled={submitting} aria-busy={submitting || undefined} className="button-primary">
          {submitting ? t('secondFactor.verifying') : t('secondFactor.verify')}
        </button>
      </form>
      <div className="page-actions">
        <button type="button" className="button-link" onClick={switchMode}>
          {mode === 'code' ? t('secondFactor.code.useRecovery') : t('secondFactor.code.useApp')}
        </button>
        <button type="button" className="button-link" onClick={() => void signOut().catch(() => undefined)}>
          {t('secondFactor.cancel')}
        </button>
      </div>
    </section>
  );
}

const RecoveryCodeField = forwardRef<HTMLInputElement, { label: string; invalid?: boolean }>(function RecoveryCodeField({ label, invalid }, ref) {
  const id = useId();
  return (
    <div className="form-field recovery-code-field">
      <label htmlFor={id}>{label}</label>
      <input ref={ref} id={id} name="recoveryCode" type="text" autoComplete="off" spellCheck={false} maxLength={32} aria-invalid={invalid ? true : undefined} />
    </div>
  );
});
