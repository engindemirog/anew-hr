import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/useAuth';
import { CodeField, CodeFailureMessage, codeFailureOf, type CodeFailure } from './CodePage';
import { EnrolPanel } from './EnrolPage';
import { RecoveryCodesPanel } from './RecoveryCodesPage';

export const SECOND_FACTOR_STATUS_URL = '/api/v1/second-factor';
export const SECOND_FACTOR_DISABLE_URL = '/api/v1/second-factor/disable';

interface Status {
  enabled: boolean;
  mandatory: boolean;
  recoveryCodesLeft: number;
}

type View =
  | { kind: 'loading' }
  | { kind: 'error' }
  | { kind: 'status'; status: Status }
  | { kind: 'enrolling' }
  | { kind: 'recovery-codes'; codes: string[] }
  | { kind: 'disabling'; status: Status };

/** Spec 0004, Requirement 4: My security — the second factor on or off, and the recovery codes left. */
export function SecurityPage() {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [view, setView] = useState<View>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [notice, setNotice] = useState<'on' | 'off'>();

  useEffect(() => {
    let current = true;
    api
      .request<Status>(SECOND_FACTOR_STATUS_URL)
      .then((status) => current && setView({ kind: 'status', status }))
      .catch(() => current && setView({ kind: 'error' }));
    return () => {
      current = false;
    };
  }, [api, attempt]);

  function reload(next?: 'on' | 'off') {
    setNotice(next);
    setView({ kind: 'loading' });
    setAttempt((n) => n + 1);
  }

  return (
    <section aria-labelledby="security-heading" className="page security-page">
      <h2 id="security-heading">{t('secondFactor.security.heading')}</h2>
      <div role="status" aria-live="polite" className="page-status" data-state={view.kind}>
        {view.kind === 'loading' && <p className="state-card">{t('secondFactor.security.loading')}</p>}
        {view.kind === 'status' && notice === 'on' && <p className="form-message">{t('secondFactor.security.switchedOn')}</p>}
        {view.kind === 'status' && notice === 'off' && <p className="form-message">{t('secondFactor.security.switchedOff')}</p>}
      </div>
      {view.kind === 'error' && (
        <div className="security-error">
          <p role="alert" className="form-message form-message-error">
            {t('secondFactor.security.error')}
          </p>
          <button type="button" onClick={() => reload()}>
            {t('secondFactor.retry')}
          </button>
        </div>
      )}
      {view.kind === 'status' && (
        <StatusCard status={view.status} onSwitchOn={() => setView({ kind: 'enrolling' })} onSwitchOff={() => setView({ kind: 'disabling', status: view.status })} />
      )}
      {view.kind === 'enrolling' && (
        <div className="card">
          <h3 className="card-title">{t('secondFactor.security.enrolHeading')}</h3>
          <div className="card-body">
            <EnrolPanel onConfirmed={(confirmed) => setView({ kind: 'recovery-codes', codes: confirmed.recoveryCodes })} />
            <button type="button" className="button-link" onClick={() => reload()}>
              {t('secondFactor.security.back')}
            </button>
          </div>
        </div>
      )}
      {view.kind === 'recovery-codes' && (
        <div className="card">
          <h3 className="card-title">{t('secondFactor.recovery.heading')}</h3>
          <div className="card-body">
            <RecoveryCodesPanel codes={view.codes} onSaved={() => reload('on')} />
          </div>
        </div>
      )}
      {view.kind === 'disabling' && <DisableCard onDone={() => reload('off')} onBack={() => setView({ kind: 'status', status: view.status })} />}
    </section>
  );
}

function StatusCard({ status, onSwitchOn, onSwitchOff }: { status: Status; onSwitchOn: () => void; onSwitchOff: () => void }) {
  const { t } = useTranslation();
  return (
    <div className="card second-factor-status" data-enabled={status.enabled}>
      <h3 className="card-title">{t('secondFactor.security.factorHeading')}</h3>
      <div className="card-body">
        <p className="status-line">{status.enabled ? t('secondFactor.security.on') : t('secondFactor.security.off')}</p>
        {status.enabled && <p className="recovery-count">{t('secondFactor.security.codesLeft', { count: status.recoveryCodesLeft })}</p>}
        {status.enabled && status.mandatory && <p className="field-hint">{t('secondFactor.security.mandatory')}</p>}
        {!status.enabled && (
          <button type="button" className="button-primary" onClick={onSwitchOn}>
            {t('secondFactor.security.switchOn')}
          </button>
        )}
        {status.enabled && !status.mandatory && (
          <button type="button" className="button-secondary" onClick={onSwitchOff}>
            {t('secondFactor.security.switchOff')}
          </button>
        )}
      </div>
    </div>
  );
}

function DisableCard({ onDone, onBack }: { onDone: () => void; onBack: () => void }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [failure, setFailure] = useState<CodeFailure>();
  const [failures, setFailures] = useState(0);
  const [submitting, setSubmitting] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => inputRef.current?.focus(), []);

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
      await api.request(SECOND_FACTOR_DISABLE_URL, { method: 'POST', body: { code } });
      onDone();
    } catch (error) {
      setSubmitting(false);
      setFailure(codeFailureOf(error));
      setFailures((n) => n + 1);
    }
  }

  return (
    <div className="card disable-second-factor">
      <h3 className="card-title">{t('secondFactor.security.switchOffHeading')}</h3>
      <div className="card-body">
        <CodeFailureMessage failure={failure} focusKey={failures} />
        <form noValidate onSubmit={(event) => void submit(event)} aria-busy={submitting} className="code-form">
          <CodeField ref={inputRef} label={t('secondFactor.codeLabel')} invalid={failure === 'invalid-code' || failure === 'required'} />
          <button type="submit" disabled={submitting} aria-busy={submitting || undefined} className="button-primary">
            {t('secondFactor.security.confirmSwitchOff')}
          </button>
        </form>
        <button type="button" className="button-link" onClick={onBack}>
          {t('secondFactor.security.back')}
        </button>
      </div>
    </div>
  );
}
