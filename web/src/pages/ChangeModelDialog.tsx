import { useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { useModelName } from './engineBadges';
import { DialogAlert, problemOf, type DialogProblem } from './engineDialogParts';
import { ENGINE_MODEL_URL, engineFieldError, type EngineProviderSetup, type EngineProviderView } from './engineProviderApi';
import { EngineSelect } from './EngineSelect';

interface ChangeModelDialogProps {
  setup: EngineProviderSetup;
  models: string[];
  onClose: () => void;
  onSaved: (view: EngineProviderView) => void;
  onReload: () => void;
}

/** Engine provider → Change model (spec 0013, AC-1): the provider's models, the current one selected; the key stays. */
export function ChangeModelDialog({ setup, models, onClose, onSaved, onReload }: ChangeModelDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const modelName = useModelName();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string>();
  const [problem, setProblem] = useState<DialogProblem>();
  const select = useRef<HTMLSelectElement>(null);
  // The busy Save stays focusable (a disabled button drops focus to the page body); a second press is ignored here.
  const inFlight = useRef(false);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (inFlight.current) return;
    inFlight.current = true;
    const model = String(new FormData(event.currentTarget).get('model') ?? '');
    setError(undefined);
    setSaving(true);
    setProblem(undefined);
    try {
      onSaved(await api.request<EngineProviderView>(ENGINE_MODEL_URL, { method: 'POST', body: { model, version: setup.version } }));
    } catch (failure) {
      inFlight.current = false;
      setSaving(false);
      if (failure instanceof ApiError && failure.status === 400) {
        setError(engineFieldError('model', failure.errors.model?.[0] ?? 'invalid'));
        queueMicrotask(() => select.current?.focus());
        return;
      }
      setError(undefined);
      setProblem((previous) => problemOf(failure, previous));
    }
  }

  return (
    <Dialog title={t('engineProvider.changeModelHeading')} onClose={onClose} busy={saving}>
      <DialogAlert problem={problem} serverText={t('engineProvider.saveError')} onReload={onReload} />
      <form noValidate onSubmit={(event) => void submit(event)} aria-busy={saving} className="dialog-form">
        <EngineSelect ref={select} name="model" label={t('engineProvider.model')} options={models.map((m) => ({ value: m, label: modelName(m) }))} defaultValue={setup.model} error={error} onChange={() => setError(undefined)} />
        <p className="field-hint">{t('engineProvider.changeModelNote')}</p>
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
