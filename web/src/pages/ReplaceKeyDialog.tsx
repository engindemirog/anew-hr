import { useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { DialogAlert, problemOf, type DialogProblem } from './engineDialogParts';
import { ENGINE_KEY_URL, engineFieldError, type EngineProviderSetup, type EngineProviderView } from './engineProviderApi';
import { Field } from './Field';

interface ReplaceKeyDialogProps {
  setup: EngineProviderSetup;
  onClose: () => void;
  onSaved: (view: EngineProviderView) => void;
  onReload: () => void;
}

/** Engine provider → Replace key (spec 0013, AC-1, AC-2): an empty password field; the old key is overwritten. */
export function ReplaceKeyDialog({ setup, onClose, onSaved, onReload }: ReplaceKeyDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string>();
  const [problem, setProblem] = useState<DialogProblem>();
  const input = useRef<HTMLInputElement>(null);
  // The busy Save stays focusable (a disabled button drops focus to the page body); a second press is ignored here.
  const inFlight = useRef(false);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (inFlight.current) return;
    inFlight.current = true;
    const apiKey = String(new FormData(event.currentTarget).get('apiKey') ?? '');
    // An earlier field error never stays beside "Saving…" (VERIFY round 1, L-2).
    setError(undefined);
    setSaving(true);
    setProblem(undefined);
    try {
      onSaved(await api.request<EngineProviderView>(ENGINE_KEY_URL, { method: 'POST', body: { apiKey, version: setup.version } }));
    } catch (failure) {
      inFlight.current = false;
      setSaving(false);
      if (failure instanceof ApiError && failure.status === 400) {
        setError(engineFieldError('apiKey', failure.errors.apiKey?.[0] ?? 'invalid'));
        queueMicrotask(() => input.current?.focus());
        return;
      }
      setError(undefined);
      setProblem((previous) => problemOf(failure, previous));
    }
  }

  return (
    <Dialog title={t('engineProvider.replaceKeyHeading')} onClose={onClose} busy={saving}>
      <DialogAlert problem={problem} serverText={t('engineProvider.saveError')} onReload={onReload} />
      <form noValidate onSubmit={(event) => void submit(event)} aria-busy={saving} className="dialog-form">
        <Field
          ref={input}
          name="apiKey"
          type="password"
          autoComplete="new-password"
          secret
          label={t('engineProvider.newApiKey')}
          hint={t('engineProvider.apiKeyHint')}
          error={error}
          onInput={() => setError(undefined)}
        />
        <div className="dialog-actions">
          <button type="button" className="button-secondary" onClick={onClose} disabled={saving}>
            {t('dialog.cancel')}
          </button>
          <button type="submit" className="button-primary engine-action" aria-disabled={saving || undefined} aria-busy={saving || undefined}>
            {saving ? t('engineProvider.saving') : t('engineProvider.save')}
          </button>
        </div>
      </form>
    </Dialog>
  );
}
