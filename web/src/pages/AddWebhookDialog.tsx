import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { LockIcon } from '../shell/icons';
import { CodeField } from './CodePage';
import {
  ADDRESS_NOT_ALLOWED,
  codeFailureOf,
  HOST_NOT_FOUND,
  NAME_TAKEN,
  WEBHOOK_EVENTS,
  WEBHOOKS_URL,
  webhookFieldError,
  type CodeFailure,
  type RegisteredWebhookEndpoint,
} from './webhooksApi';

type FieldName = 'name' | 'url' | 'events';

interface AddWebhookDialogProps {
  maxEndpoints: number;
  onClose: () => void;
  /** The endpoint exists: the list reloads behind the secret step. */
  onRegistered: (name: string) => void;
  /** The limit was reached meanwhile: the list reloads. */
  onReload: () => void;
}

/**
 * Webhooks → Add endpoint (spec 0024, AC-1, AC-2, AC-10): name, an https address, the events and a fresh authenticator
 * code; the address is judged on the server (busy: "Checking the address…"); then the secret step — the signing
 * secret shown this once, copyable, kept only in this dialog's memory.
 */
export function AddWebhookDialog({ maxEndpoints, onClose, onRegistered, onReload }: AddWebhookDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const nameId = useId();
  const urlId = useId();
  const eventsId = useId();
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({});
  // focus: whether the alert takes focus — not when a field is refused too, which takes it first (VERIFY round 1, Info-4a).
  const [failure, setFailure] = useState<{ kind: CodeFailure; at: number; focus: boolean }>();
  const [checking, setChecking] = useState(false);
  const [registered, setRegistered] = useState<RegisteredWebhookEndpoint>();
  const inFlight = useRef(false);
  const nameRef = useRef<HTMLInputElement>(null);
  const urlRef = useRef<HTMLInputElement>(null);
  const firstEventRef = useRef<HTMLInputElement>(null);
  const codeRef = useRef<HTMLInputElement>(null);
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (failure?.focus) alertRef.current?.focus();
  }, [failure]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    // A second press while the first is sent is ignored, before any state has rendered.
    if (inFlight.current) return;
    const data = new FormData(event.currentTarget);
    const name = String(data.get('name') ?? '');
    const body = {
      name,
      url: String(data.get('url') ?? '').trim(),
      events: data.getAll('events').map(String),
      code: String(data.get('code') ?? '').trim(),
    };
    inFlight.current = true;
    setChecking(true);
    setFailure(undefined);
    try {
      const answer = await api.request<RegisteredWebhookEndpoint>(WEBHOOKS_URL, { method: 'POST', body });
      setRegistered(answer);
      onRegistered(name.trim());
    } catch (error) {
      inFlight.current = false;
      setChecking(false);
      const next: Partial<Record<FieldName, string>> = {};
      if (error instanceof ApiError && error.status === 400 && error.code === 'validation') {
        if (error.errors.name?.length) next.name = error.errors.name[0];
        if (error.errors.url?.length) next.url = error.errors.url[0];
        if (error.errors.events?.length) next.events = error.errors.events[0];
      } else if (error instanceof ApiError && (error.code === ADDRESS_NOT_ALLOWED || error.code === HOST_NOT_FOUND)) {
        next.url = error.code;
      } else if (error instanceof ApiError && error.code === NAME_TAKEN) {
        next.name = NAME_TAKEN;
      }
      setErrors(next);
      const codeMissing = error instanceof ApiError && error.status === 400 && (error.errors?.code?.length ?? 0) > 0;
      const kind: CodeFailure | undefined = codeMissing ? 'code-required' : next.url || next.name || next.events ? undefined : codeFailureOf(error);
      if (next.name) queueMicrotask(() => nameRef.current?.focus());
      else if (next.url) queueMicrotask(() => urlRef.current?.focus());
      else if (next.events) queueMicrotask(() => firstEventRef.current?.focus());
      const fieldRefused = Boolean(next.name || next.url || next.events);
      if (kind) setFailure((previous) => ({ kind, at: (previous?.at ?? 0) + 1, focus: !fieldRefused }));
      if (kind === 'invalid-code' || kind === 'code-required' || kind === 'locked') {
        if (codeRef.current) codeRef.current.value = '';
      }
      if (kind === 'limit') onReload();
    }
  }

  if (registered) {
    return (
      <Dialog key="secret" title={t('webhooks.dialog.heading')} onClose={onClose}>
        <SecretStep value={registered.secret} onDone={onClose} />
      </Dialog>
    );
  }

  const failureText = failure && {
    'code-required': t('webhooks.dialog.codeRequired'),
    'invalid-code': t('secondFactor.invalidCode'),
    locked: t('signIn.locked'),
    limit: t('webhooks.limit', { max: maxEndpoints }),
    changed: t('webhooks.dialog.serverError'),
    server: t('webhooks.dialog.serverError'),
  }[failure.kind];
  const nameError = errors.name ? t(webhookFieldError('name', errors.name)!) : undefined;
  const urlError = errors.url ? t(webhookFieldError('url', errors.url)!) : undefined;
  const eventsError = errors.events ? t(webhookFieldError('events', errors.events)!) : undefined;
  const codeInvalid = failure?.kind === 'invalid-code' || failure?.kind === 'code-required';

  return (
    <Dialog key="form" title={t('webhooks.dialog.heading')} onClose={onClose} busy={checking}>
      {failureText && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={failure.at}>
          {failureText}
        </p>
      )}
      <form noValidate onSubmit={(event) => void submit(event)} aria-busy={checking} className="dialog-form webhook-form">
        <div className="form-field">
          <label htmlFor={nameId}>{t('webhooks.dialog.name')}</label>
          <input
            ref={nameRef}
            id={nameId}
            name="name"
            type="text"
            autoComplete="off"
            data-autofocus
            aria-invalid={nameError ? true : undefined}
            aria-describedby={nameError ? `${nameId}-error` : undefined}
            onInput={() => setErrors((current) => ({ ...current, name: undefined }))}
          />
          {nameError && (
            <p id={`${nameId}-error`} className="field-error">
              {nameError}
            </p>
          )}
        </div>
        <div className="form-field">
          <label htmlFor={urlId}>{t('webhooks.dialog.address')}</label>
          <input
            ref={urlRef}
            id={urlId}
            name="url"
            type="url"
            inputMode="url"
            autoComplete="off"
            spellCheck={false}
            className="webhook-address-input"
            aria-invalid={urlError ? true : undefined}
            aria-describedby={[`${urlId}-hint`, urlError ? `${urlId}-error` : null].filter(Boolean).join(' ')}
            onInput={() => setErrors((current) => ({ ...current, url: undefined }))}
          />
          <p id={`${urlId}-hint`} className="field-hint">
            {t('webhooks.dialog.addressHint')}
          </p>
          {urlError && (
            <p id={`${urlId}-error`} className="field-error">
              {urlError}
            </p>
          )}
        </div>
        <fieldset className="choice-field" aria-describedby={eventsError ? `${eventsId}-error` : undefined}>
          <legend>{t('webhooks.dialog.events')}</legend>
          <div className="reason-options">
            {WEBHOOK_EVENTS.map((type, index) => (
              <label key={type} className="radio-option">
                <input
                  ref={index === 0 ? firstEventRef : undefined}
                  type="checkbox"
                  name="events"
                  value={type}
                  aria-invalid={eventsError ? true : undefined}
                  onChange={() => setErrors((current) => ({ ...current, events: undefined }))}
                />
                {t(`webhooks.event.${type}`)}
              </label>
            ))}
          </div>
          {eventsError && (
            <p id={`${eventsId}-error`} className="field-error">
              {eventsError}
            </p>
          )}
        </fieldset>
        <CodeField ref={codeRef} label={t('webhooks.dialog.code')} hint={t('webhooks.dialog.codeHint')} invalid={codeInvalid} />
        <p className="pipeline-notice webhook-notice">
          <LockIcon />
          <span>{t('webhooks.dialog.notice')}</span>
        </p>
        <div className="dialog-actions">
          <button type="button" className="button-secondary" onClick={onClose} disabled={checking}>
            {t('dialog.cancel')}
          </button>
          <button type="submit" className="button-primary" disabled={checking} aria-busy={checking || undefined}>
            {checking ? t('webhooks.dialog.checking') : t('webhooks.dialog.add')}
          </button>
        </div>
      </form>
    </Dialog>
  );
}

/** The signing secret, shown this once (spec 0023's shown-once step): selectable, copyable, the copy announced. */
function SecretStep({ value, onDone }: { value: string; onDone: () => void }) {
  const { t } = useTranslation();
  const id = useId();
  const [copied, setCopied] = useState<'yes' | 'no'>();

  async function copy() {
    try {
      await navigator.clipboard.writeText(value);
      setCopied('yes');
    } catch {
      setCopied('no');
    }
  }

  return (
    <div className="webhook-secret">
      <div className="form-field">
        <label htmlFor={id}>{t('webhooks.secret.label')}</label>
        <input
          id={id}
          readOnly
          value={value}
          className="webhook-secret-value"
          spellCheck={false}
          autoComplete="off"
          aria-describedby={`${id}-hint`}
          onFocus={(event) => event.currentTarget.select()}
        />
        <p id={`${id}-hint`} className="field-hint webhook-secret-warning">
          {t('webhooks.secret.warning')}
        </p>
      </div>
      <div className="dialog-actions">
        <button type="button" className="button-secondary" data-autofocus onClick={() => void copy()}>
          {copied === 'yes' ? t('webhooks.secret.copied') : t('webhooks.secret.copy')}
        </button>
        <button type="button" className="button-primary" onClick={onDone}>
          {t('webhooks.secret.done')}
        </button>
      </div>
      <p role="status" className="copy-status">
        {copied === 'yes' ? t('webhooks.secret.copied') : copied === 'no' ? t('webhooks.secret.copyFailed') : ''}
      </p>
    </div>
  );
}
