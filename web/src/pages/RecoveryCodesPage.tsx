import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/useAuth';

/**
 * The 10 recovery codes, shown once (spec 0004, Requirement 3). They are plain text the person can
 * select or copy; continuing needs the "saved" confirmation.
 */
export function RecoveryCodesPanel({ codes, onSaved, busy = false }: { codes: string[]; onSaved: () => void; busy?: boolean }) {
  const { t } = useTranslation();
  const confirmId = useId();
  const [saved, setSaved] = useState(false);
  const [copied, setCopied] = useState<'yes' | 'no'>();

  async function copy() {
    try {
      await navigator.clipboard.writeText(codes.join('\n'));
      setCopied('yes');
    } catch {
      setCopied('no');
    }
  }

  return (
    <div className="recovery-codes">
      <p className="page-intro">{t('secondFactor.recovery.intro')}</p>
      <ol className="recovery-code-list" aria-label={t('secondFactor.recovery.listLabel')}>
        {codes.map((code) => (
          <li key={code}>
            <code>{code}</code>
          </li>
        ))}
      </ol>
      <button type="button" className="button-secondary" onClick={() => void copy()}>
        {t('secondFactor.recovery.copy')}
      </button>
      <p role="status" className="copy-status">
        {copied === 'yes' ? t('secondFactor.recovery.copied') : copied === 'no' ? t('secondFactor.recovery.copyFailed') : ''}
      </p>
      <div className="form-field form-check">
        <input id={confirmId} type="checkbox" checked={saved} onChange={(event) => setSaved(event.currentTarget.checked)} />
        <label htmlFor={confirmId}>{t('secondFactor.recovery.confirm')}</label>
      </div>
      <button type="button" className="button-primary" disabled={!saved || busy} aria-busy={busy || undefined} onClick={onSaved}>
        {t('secondFactor.recovery.continue')}
      </button>
    </div>
  );
}

/** After enrolment at sign-in: the codes, then Home. */
export function RecoveryCodesPage({ codes }: { codes: string[] }) {
  const { t } = useTranslation();
  const { recoveryCodesSaved } = useAuth();
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);

  async function onSaved() {
    setBusy(true);
    setFailed(false);
    try {
      await recoveryCodesSaved();
    } catch {
      setBusy(false);
      setFailed(true);
    }
  }

  return (
    <section aria-labelledby="recovery-heading" className="page recovery-codes-page">
      <h2 id="recovery-heading">{t('secondFactor.recovery.heading')}</h2>
      {failed && (
        <p role="alert" className="form-message form-message-error">
          {t('secondFactor.serverError')}
        </p>
      )}
      <RecoveryCodesPanel codes={codes} onSaved={() => void onSaved()} busy={busy} />
    </section>
  );
}
