import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useAuth, type EnrolmentConfirmed } from '../auth/useAuth';
import { CodeField, CodeFailureMessage, codeFailureOf, type CodeFailure } from './CodePage';

export const ENROLMENT_URL = '/api/v1/second-factor/enrolment';
export const ENROLMENT_CONFIRM_URL = '/api/v1/second-factor/enrolment/confirm';

interface EnrolmentKey {
  key: string;
  link: string;
  qrCodeSvg: string;
}

/** The server's SVG as an image: an <img> runs no script, whatever the SVG holds. */
function imageOf(svg: string): string {
  return `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`;
}

/** The key in groups of four, easier to type into an app. */
function grouped(key: string): string {
  return key.replace(/(.{4})/g, '$1 ').trim();
}

/**
 * Enrolment (spec 0004, Requirement 3): a new key as a scannable image and as typed text, then a
 * current code from the app. Used at sign-in and from My security.
 */
export function EnrolPanel({ onConfirmed }: { onConfirmed: (confirmed: EnrolmentConfirmed) => void }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [key, setKey] = useState<EnrolmentKey | 'loading' | 'error'>('loading');
  const [attempt, setAttempt] = useState(0);
  const [failure, setFailure] = useState<CodeFailure>();
  const [failures, setFailures] = useState(0);
  const [submitting, setSubmitting] = useState(false);
  const started = useRef(-1);
  const keyLabelId = useId();

  useEffect(() => {
    // Once per attempt, also under StrictMode: each start replaces the key the person may be scanning.
    if (started.current === attempt) return;
    started.current = attempt;
    api
      .request<EnrolmentKey>(ENROLMENT_URL, { method: 'POST' })
      .then(setKey)
      .catch(() => setKey('error'));
  }, [api, attempt]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const code = String(new FormData(event.currentTarget).get('code') ?? '').trim();
    if (!code) {
      setFailure('required');
      setFailures((n) => n + 1);
      return;
    }
    setSubmitting(true);
    setFailure(undefined);
    try {
      onConfirmed(await api.request<EnrolmentConfirmed>(ENROLMENT_CONFIRM_URL, { method: 'POST', body: { code } }));
    } catch (error) {
      setSubmitting(false);
      setFailure(codeFailureOf(error));
      setFailures((n) => n + 1);
    }
  }

  if (key === 'loading') {
    return (
      <p role="status" className="page-status state-card">
        {t('secondFactor.enrol.loading')}
      </p>
    );
  }

  if (key === 'error') {
    return (
      <div className="page-status enrol-error">
        <p role="alert" className="form-message form-message-error">
          {t('secondFactor.serverError')}
        </p>
        <button
          type="button"
          onClick={() => {
            setKey('loading');
            setAttempt((n) => n + 1);
          }}
        >
          {t('secondFactor.retry')}
        </button>
      </div>
    );
  }

  return (
    <div className="enrol-panel">
      <ol className="enrol-steps">
        <li>
          <p>{t('secondFactor.enrol.scan')}</p>
          <img className="enrol-qr" src={imageOf(key.qrCodeSvg)} alt={t('secondFactor.enrol.qrAlt')} width={200} height={200} />
        </li>
        <li>
          {/* A <code> cannot carry a name (review round 1, I-5): the instruction names the group holding the key. */}
          <div role="group" aria-labelledby={keyLabelId} className="enrol-key-group">
            <p id={keyLabelId}>{t('secondFactor.enrol.typeKey')}</p>
            <code className="enrol-key">{grouped(key.key)}</code>
          </div>
        </li>
        <li>
          <CodeFailureMessage failure={failure} focusKey={failures} />
          <form noValidate onSubmit={(event) => void submit(event)} aria-busy={submitting} className="code-form">
            <CodeField label={t('secondFactor.codeLabel')} hint={t('secondFactor.enrol.codeHint')} invalid={failure === 'invalid-code' || failure === 'required'} />
            <button type="submit" disabled={submitting} aria-busy={submitting || undefined} className="button-primary">
              {submitting ? t('secondFactor.verifying') : t('secondFactor.enrol.submit')}
            </button>
          </form>
        </li>
      </ol>
    </div>
  );
}

/** A mandatory role's first sign-in: enrolment cannot be skipped, only cancelled by signing out (Requirement 2). */
export function EnrolPage() {
  const { t } = useTranslation();
  const { enrolmentConfirmed, signOut } = useAuth();
  return (
    <section aria-labelledby="enrol-heading" className="page enrol-page">
      <h2 id="enrol-heading">{t('secondFactor.enrol.heading')}</h2>
      <p className="page-intro">{t('secondFactor.enrol.intro')}</p>
      <EnrolPanel onConfirmed={enrolmentConfirmed} />
      <div className="page-actions">
        <button type="button" className="button-link" onClick={() => void signOut().catch(() => undefined)}>
          {t('secondFactor.cancel')}
        </button>
      </div>
    </section>
  );
}
