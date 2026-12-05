import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { useModelName } from './engineBadges';
import { ENGINE_EXISTS, ENGINE_PROVIDER_URL, engineFieldError, type EngineProviderChoice, type EngineProviderView } from './engineProviderApi';
import { EngineSelect } from './EngineSelect';
import { Field } from './Field';

const FIELDS = ['provider', 'model', 'apiKey'] as const;
type FieldName = (typeof FIELDS)[number];

interface EngineProviderFormProps {
  choices: EngineProviderChoice[];
  onSaved: (view: EngineProviderView) => void;
  /** Someone else set a provider up meanwhile: the screen reads the set-up again. */
  onReload: () => void;
}

/**
 * Spec 0013, AC-1 and AC-2: the provider (a list holding Anthropic), the model (the provider's default
 * preselected) and the API key, a password field never prefilled and never autofilled.
 */
export function EngineProviderForm({ choices, onSaved, onReload }: EngineProviderFormProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const modelName = useModelName();
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({});
  const [saving, setSaving] = useState(false);
  const [problem, setProblem] = useState<{ kind: 'server' | 'exists'; at: number }>();
  const inputs = useRef<Partial<Record<FieldName, HTMLInputElement | HTMLSelectElement | null>>>({});
  const alertRef = useRef<HTMLDivElement>(null);
  // The busy Save stays focusable (a disabled button drops focus to the page body), so a second press is ignored
  // here instead, before any state has rendered (VERIFY round 1, L-1).
  const inFlight = useRef(false);
  // One provider today (Anthropic); a second one (B-75) makes the model list follow the chosen provider.
  const choice = choices[0];

  useEffect(() => {
    if (problem) alertRef.current?.focus();
  }, [problem]);

  /** A field's error goes as soon as the field is edited (VERIFY round 1, L-2). */
  const clear = (field: FieldName) => setErrors((current) => (current[field] ? { ...current, [field]: undefined } : current));

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (inFlight.current) return;
    inFlight.current = true;
    const form = event.currentTarget;
    const data = new FormData(form);
    const body = { provider: String(data.get('provider') ?? ''), model: String(data.get('model') ?? ''), apiKey: String(data.get('apiKey') ?? '') };
    // An earlier field error never stays beside "Saving…" (VERIFY round 1, L-2).
    setErrors({});
    setSaving(true);
    setProblem(undefined);
    try {
      const view = await api.request<EngineProviderView>(ENGINE_PROVIDER_URL, { method: 'PUT', body });
      onSaved(view);
    } catch (error) {
      inFlight.current = false;
      setSaving(false);
      if (error instanceof ApiError && error.status === 400) {
        const next = Object.fromEntries(FIELDS.filter((f) => error.errors[f]?.length).map((f) => [f, engineFieldError(f, error.errors[f][0])]));
        setErrors(next);
        const first = FIELDS.find((f) => next[f]);
        if (first) queueMicrotask(() => inputs.current[first]?.focus());
        return;
      }
      setErrors({});
      setProblem((previous) => ({ kind: error instanceof ApiError && error.code === ENGINE_EXISTS ? 'exists' : 'server', at: (previous?.at ?? 0) + 1 }));
    }
  }

  return (
    <form noValidate onSubmit={(event) => void submit(event)} aria-busy={saving} className="engine-form" aria-labelledby="engine-form-heading">
      <h3 id="engine-form-heading" className="card-title details-card-title">
        {t('engineProvider.formHeading')}
      </h3>
      {problem && (
        <div role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={problem.at}>
          <p>{problem.kind === 'exists' ? t('engineProvider.exists') : t('engineProvider.saveError')}</p>
          {problem.kind === 'exists' && (
            <button type="button" className="button-secondary" onClick={onReload}>
              {t('engineProvider.reload')}
            </button>
          )}
        </div>
      )}
      <EngineSelect
        ref={(el) => { inputs.current.provider = el; }}
        name="provider"
        label={t('engineProvider.provider')}
        options={choices.map((c) => ({ value: c.provider, label: t(`engineProviderName.${c.provider}`) }))}
        defaultValue={choice?.provider ?? ''}
        error={errors.provider}
        onChange={() => clear('provider')}
      />
      <EngineSelect
        ref={(el) => { inputs.current.model = el; }}
        name="model"
        label={t('engineProvider.model')}
        options={(choice?.models ?? []).map((m) => ({ value: m, label: modelName(m) }))}
        defaultValue={choice?.defaultModel ?? ''}
        error={errors.model}
        onChange={() => clear('model')}
      />
      <Field
        ref={(el) => { inputs.current.apiKey = el; }}
        name="apiKey"
        type="password"
        autoComplete="new-password"
        secret
        label={t('engineProvider.apiKey')}
        hint={t('engineProvider.apiKeyHint')}
        error={errors.apiKey}
        onInput={() => clear('apiKey')}
      />
      <div className="form-actions">
        <button type="submit" className="button-primary engine-action" aria-disabled={saving || undefined} aria-busy={saving || undefined}>
          {saving ? t('engineProvider.saving') : t('engineProvider.save')}
        </button>
      </div>
    </form>
  );
}
