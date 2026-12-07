import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { LockIcon } from '../shell/icons';
import { CodeField } from './CodePage';
import { Field } from './Field';
import {
  createFailureOf,
  DEFAULT_EXPIRY_DAYS,
  EXPIRY_DAYS,
  INTEGRATION_KEYS_URL,
  INTEGRATION_PERMISSIONS,
  keyFieldError,
  NAME_TAKEN,
  type CreatedIntegrationKey,
  type CreateFailure,
} from './integrationKeysApi';

type FieldName = 'name' | 'permissions';

interface CreateIntegrationKeyDialogProps {
  maxActive: number;
  onClose: () => void;
  /** The key exists: the list reloads behind the secret step. */
  onCreated: (name: string) => void;
  /** The limit was reached meanwhile: the list reloads. */
  onReload: () => void;
}

/**
 * Integration keys → Create key (spec 0023, AC-1, AC-10): name, permissions, expiry and a fresh authenticator code;
 * then the secret step — the key shown this once, copyable, kept only in this dialog's memory.
 */
export function CreateIntegrationKeyDialog({ maxActive, onClose, onCreated, onReload }: CreateIntegrationKeyDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const permissionsId = useId();
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({});
  const [failure, setFailure] = useState<{ kind: CreateFailure; at: number }>();
  const [creating, setCreating] = useState(false);
  const [created, setCreated] = useState<CreatedIntegrationKey>();
  const inFlight = useRef(false);
  const nameRef = useRef<HTMLInputElement>(null);
  const firstPermissionRef = useRef<HTMLInputElement>(null);
  const codeRef = useRef<HTMLInputElement>(null);
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (failure) alertRef.current?.focus();
  }, [failure]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    // A second press while the first is sent is ignored, before any state has rendered.
    if (inFlight.current) return;
    const data = new FormData(event.currentTarget);
    const name = String(data.get('name') ?? '');
    const body = {
      name,
      permissions: data.getAll('permissions').map(String),
      expiresInDays: Number(data.get('expiresInDays') ?? DEFAULT_EXPIRY_DAYS),
      code: String(data.get('code') ?? '').trim(),
    };
    inFlight.current = true;
    setCreating(true);
    setFailure(undefined);
    try {
      const answer = await api.request<CreatedIntegrationKey>(INTEGRATION_KEYS_URL, { method: 'POST', body });
      setCreated(answer);
      onCreated(name.trim());
    } catch (error) {
      inFlight.current = false;
      setCreating(false);
      const next: Partial<Record<FieldName, string>> = {};
      if (error instanceof ApiError && error.status === 400) {
        if (error.errors.name?.length) next.name = error.errors.name[0];
        if (error.errors.permissions?.length) next.permissions = error.errors.permissions[0];
      } else if (error instanceof ApiError && error.code === NAME_TAKEN) {
        next.name = NAME_TAKEN;
      }
      setErrors(next);
      const codeMissing = error instanceof ApiError && error.status === 400 && (error.errors.code?.length ?? 0) > 0;
      const kind: CreateFailure | undefined = codeMissing ? 'code-required' : createFailureOf(error);
      if (next.name) queueMicrotask(() => nameRef.current?.focus());
      else if (next.permissions) queueMicrotask(() => firstPermissionRef.current?.focus());
      else if (kind) setFailure((previous) => ({ kind, at: (previous?.at ?? 0) + 1 }));
      if (kind === 'invalid-code' || kind === 'code-required' || kind === 'locked') {
        if (codeRef.current) codeRef.current.value = '';
      }
      if (kind === 'limit') onReload();
    }
  }

  if (created) {
    return (
      <Dialog key="secret" title={t('integrationKeys.dialog.heading')} onClose={onClose}>
        <SecretStep value={created.key} onDone={onClose} />
      </Dialog>
    );
  }

  const failureText = failure && {
    'code-required': t('integrationKeys.dialog.codeRequired'),
    'invalid-code': t('integrationKeys.dialog.invalidCode'),
    locked: t('integrationKeys.dialog.locked'),
    limit: t('integrationKeys.limit', { max: maxActive }),
    server: t('integrationKeys.dialog.serverError'),
  }[failure.kind];
  const permissionsError = errors.permissions ? t(keyFieldError(errors.permissions)!) : undefined;
  const codeInvalid = failure?.kind === 'invalid-code' || failure?.kind === 'code-required';

  return (
    <Dialog key="form" title={t('integrationKeys.dialog.heading')} onClose={onClose} busy={creating}>
      {failureText && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={failure.at}>
          {failureText}
        </p>
      )}
      <form noValidate onSubmit={(event) => void submit(event)} aria-busy={creating} className="dialog-form integration-key-form">
        <Field
          ref={nameRef}
          name="name"
          label={t('integrationKeys.dialog.name')}
          autoComplete="off"
          error={keyFieldError(errors.name)}
          onInput={() => setErrors((current) => ({ ...current, name: undefined }))}
        />
        <fieldset className="choice-field" aria-describedby={permissionsError ? `${permissionsId}-error` : undefined}>
          <legend>{t('integrationKeys.dialog.permissions')}</legend>
          <div className="reason-options">
            {INTEGRATION_PERMISSIONS.map((permission, index) => (
              <label key={permission} className="radio-option">
                <input
                  ref={index === 0 ? firstPermissionRef : undefined}
                  type="checkbox"
                  name="permissions"
                  value={permission}
                  aria-invalid={permissionsError ? true : undefined}
                  onChange={() => setErrors((current) => ({ ...current, permissions: undefined }))}
                />
                {t(`integrationKeys.permission.${permission}`)}
              </label>
            ))}
          </div>
          {permissionsError && (
            <p id={`${permissionsId}-error`} className="field-error">
              {permissionsError}
            </p>
          )}
        </fieldset>
        <fieldset className="choice-field">
          <legend>{t('integrationKeys.dialog.expires')}</legend>
          <div className="radio-row">
            {EXPIRY_DAYS.map((days) => (
              <label key={days} className="radio-option">
                <input type="radio" name="expiresInDays" value={days} defaultChecked={days === DEFAULT_EXPIRY_DAYS} />
                {t('integrationKeys.dialog.days', { days })}
              </label>
            ))}
          </div>
        </fieldset>
        <CodeField ref={codeRef} label={t('integrationKeys.dialog.code')} invalid={codeInvalid} />
        <p className="pipeline-notice integration-key-notice">
          <LockIcon />
          <span>{t('integrationKeys.dialog.notice')}</span>
        </p>
        <div className="dialog-actions">
          <button type="button" className="button-secondary" onClick={onClose} disabled={creating}>
            {t('dialog.cancel')}
          </button>
          <button type="submit" className="button-primary" disabled={creating} aria-busy={creating || undefined}>
            {creating ? t('integrationKeys.dialog.creating') : t('integrationKeys.dialog.create')}
          </button>
        </div>
      </form>
    </Dialog>
  );
}

/** The key, shown this once (spec 0004's shown-once pattern): selectable, copyable from the keyboard, the copy announced. */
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
    <div className="integration-key-secret">
      <div className="form-field">
        <label htmlFor={id}>{t('integrationKeys.secret.label')}</label>
        <input
          id={id}
          readOnly
          value={value}
          className="integration-key-value"
          spellCheck={false}
          autoComplete="off"
          aria-describedby={`${id}-hint`}
          onFocus={(event) => event.currentTarget.select()}
        />
        <p id={`${id}-hint`} className="field-hint integration-key-warning">
          {t('integrationKeys.secret.warning')}
        </p>
      </div>
      <div className="dialog-actions">
        <button type="button" className="button-secondary" data-autofocus onClick={() => void copy()}>
          {copied === 'yes' ? t('integrationKeys.secret.copied') : t('integrationKeys.secret.copy')}
        </button>
        <button type="button" className="button-primary" onClick={onDone}>
          {t('integrationKeys.secret.done')}
        </button>
      </div>
      <p role="status" className="copy-status">
        {copied === 'yes' ? t('integrationKeys.secret.copied') : copied === 'no' ? t('integrationKeys.secret.copyFailed') : ''}
      </p>
    </div>
  );
}
