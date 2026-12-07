import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { WebhookCodeField } from './webhookCodeField';
import { ALREADY_CHANGED, codeFailureOf, DELETED, webhookActionUrl, type CodeFailure, type WebhookEndpoint } from './webhooksApi';

export type WebhookAction = 'disable' | 'enable' | 'delete';

interface WebhookStatusDialogProps {
  action: WebhookAction;
  endpoint: WebhookEndpoint;
  onClose: () => void;
  onDone: () => void;
  /** Changed meanwhile by someone else (or deleted): the dialog closes and the list reloads. */
  onChangedMeanwhile: () => void;
}

/**
 * Webhooks → Disable, Enable, Delete (spec 0024, AC-8, AC-10). Disable and delete confirm by name, no code is asked —
 * they only stop data leaving; enable asks a fresh authenticator code, as registering does.
 */
export function WebhookStatusDialog({ action, endpoint, onClose, onDone, onChangedMeanwhile }: WebhookStatusDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [working, setWorking] = useState(false);
  const [failure, setFailure] = useState<{ kind: CodeFailure; at: number }>();
  const inFlight = useRef(false);
  const alertRef = useRef<HTMLParagraphElement>(null);
  const codeRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (failure) alertRef.current?.focus();
  }, [failure]);

  async function run(event?: FormEvent<HTMLFormElement>) {
    event?.preventDefault();
    if (inFlight.current) return;
    const code = event ? String(new FormData(event.currentTarget).get('code') ?? '').trim() : undefined;
    inFlight.current = true;
    setWorking(true);
    setFailure(undefined);
    try {
      await api.request(webhookActionUrl(endpoint.id, action), { method: 'POST', body: action === 'enable' ? { code } : undefined });
      onDone();
    } catch (error) {
      inFlight.current = false;
      setWorking(false);
      if (error instanceof ApiError && (error.code === ALREADY_CHANGED || error.code === DELETED)) {
        onChangedMeanwhile();
        return;
      }

      const codeMissing = error instanceof ApiError && error.status === 400 && (error.errors.code?.length ?? 0) > 0;
      const kind = codeMissing ? 'code-required' : (codeFailureOf(error) ?? 'server');
      setFailure((previous) => ({ kind, at: (previous?.at ?? 0) + 1 }));
      if (codeRef.current && (kind === 'invalid-code' || kind === 'code-required' || kind === 'locked')) codeRef.current.value = '';
    }
  }

  const failureText = failure && {
    'code-required': t('webhooks.dialog.codeRequired'),
    'invalid-code': t('secondFactor.invalidCode'),
    locked: t('signIn.locked'),
    limit: t(`webhooks.${action}Dialog.serverError`),
    changed: t('webhooks.changedMeanwhile'),
    server: t(`webhooks.${action}Dialog.serverError`),
  }[failure.kind];
  const alert = failureText && (
    <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={failure.at}>
      {failureText}
    </p>
  );
  const confirmClass = action === 'delete' ? 'button-danger-solid' : 'button-primary';
  const label = working ? t(`webhooks.${action}Dialog.working`) : t(`webhooks.${action}Dialog.confirm`);

  if (action === 'enable') {
    const codeInvalid = failure?.kind === 'invalid-code' || failure?.kind === 'code-required';
    return (
      <Dialog title={t('webhooks.enableDialog.heading')} onClose={onClose} busy={working}>
        {alert}
        <form noValidate onSubmit={(event) => void run(event)} aria-busy={working} className="dialog-form">
          <p className="webhook-dialog-body">{t('webhooks.enableDialog.body', { name: endpoint.name })}</p>
          <WebhookCodeField ref={codeRef} invalid={codeInvalid} />
          <div className="dialog-actions">
            <button type="button" className="button-secondary" disabled={working} onClick={onClose}>
              {t('dialog.cancel')}
            </button>
            <button type="submit" className={confirmClass} disabled={working} aria-busy={working || undefined}>
              {label}
            </button>
          </div>
        </form>
      </Dialog>
    );
  }

  return (
    <Dialog title={t(`webhooks.${action}Dialog.heading`)} onClose={onClose} busy={working}>
      {alert}
      <p className="webhook-dialog-body">{t(`webhooks.${action}Dialog.body`, { name: endpoint.name })}</p>
      <div className="dialog-actions">
        <button type="button" className="button-secondary" disabled={working} onClick={onClose}>
          {t('dialog.cancel')}
        </button>
        <button type="button" className={confirmClass} disabled={working} aria-busy={working || undefined} data-autofocus onClick={() => void run()}>
          {label}
        </button>
      </div>
    </Dialog>
  );
}
