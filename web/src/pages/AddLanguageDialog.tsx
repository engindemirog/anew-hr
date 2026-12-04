import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { LANGUAGES_URL } from '../i18n/LanguagesProvider';
import { Dialog } from '../shell/Dialog';
import { Field } from './Field';

const FIELDS = ['tag', 'name'] as const;
type FieldName = (typeof FIELDS)[number];

/** The name's own limit is 50 characters (the shared "too long" text speaks of 100). */
function codeFor(field: FieldName, code: string): string {
  return field === 'name' && code === 'validation.too-long' ? 'validation.language-name-too-long' : code;
}

/** Languages → Add language (spec 0006, AC-2): a tag and the language's own name. */
export function AddLanguageDialog({ onClose, onAdded }: { onClose: () => void; onAdded: (name: string) => void }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({});
  const [saving, setSaving] = useState(false);
  const [serverError, setServerError] = useState(0);
  const inputs = useRef<Partial<Record<FieldName, HTMLInputElement | null>>>({});
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (serverError > 0) alertRef.current?.focus();
  }, [serverError]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const body = { tag: String(data.get('tag') ?? '').trim(), name: String(data.get('name') ?? '') };
    setSaving(true);
    try {
      await api.request(LANGUAGES_URL, { method: 'POST', body });
      onAdded(body.name.trim());
    } catch (error) {
      setSaving(false);
      let next: Partial<Record<FieldName, string>> | undefined;
      if (error instanceof ApiError && error.status === 400) {
        next = Object.fromEntries(FIELDS.filter((f) => error.errors[f]?.length).map((f) => [f, codeFor(f, error.errors[f][0])]));
      } else if (error instanceof ApiError && error.code === 'languages.tag-taken') {
        next = { tag: 'validation.language-tag-taken' };
      }
      if (next) {
        setErrors(next);
        const first = FIELDS.find((f) => next[f]);
        if (first) queueMicrotask(() => inputs.current[first]?.focus());
      } else {
        setErrors({});
        setServerError((value) => value + 1);
      }
    }
  }

  return (
    <Dialog title={t('addLanguage.heading')} onClose={onClose} busy={saving}>
      {serverError > 0 && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={serverError}>
          {t('addLanguage.serverError')}
        </p>
      )}
      <form noValidate onSubmit={(event) => void submit(event)} aria-busy={saving} className="dialog-form">
        <Field ref={(el) => { inputs.current.tag = el; }} name="tag" label={t('addLanguage.tag')} hint={t('addLanguage.tagHint')} autoComplete="off" error={errors.tag} />
        <Field ref={(el) => { inputs.current.name = el; }} name="name" label={t('addLanguage.name')} hint={t('addLanguage.nameHint')} autoComplete="off" error={errors.name} />
        <div className="dialog-actions">
          <button type="button" className="button-secondary" onClick={onClose} disabled={saving}>
            {t('dialog.cancel')}
          </button>
          <button type="submit" className="button-primary" disabled={saving} aria-busy={saving || undefined}>
            {saving ? t('addLanguage.saving') : t('addLanguage.save')}
          </button>
        </div>
      </form>
    </Dialog>
  );
}
