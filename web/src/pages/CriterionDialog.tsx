import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { criteriaApi, type CriterionValues } from './criteriaApi';
import { criteriaSuggestionApi, type AcceptedSuggestion, type CriterionSuggestion } from './criteriaSuggestionApi';
import { CRITERION_TYPES, type Criterion } from './criterionBadges';
import type { PositionDetails } from './positionBadges';

type FieldName = 'text' | 'type' | 'note';
const FIELD_ORDER: FieldName[] = ['text', 'type', 'note'];

/** Each field's text for a server code (spec 0009, Requirement 2); any other code is "not valid". */
const FIELD_TEXTS: Record<string, Partial<Record<FieldName, string>>> = {
  'validation.required': { text: 'criterionDialog.textRequired', type: 'criterionDialog.typeInvalid', note: 'criterionDialog.noteRequired' },
  'validation.too-long': { text: 'criterionDialog.textTooLong', note: 'criterionDialog.noteTooLong' },
  'validation.single-line': { text: 'criterionDialog.textSingleLine' },
  'criteria.type-invalid': { type: 'criterionDialog.typeInvalid' },
};

/** Refusals the dialog explains in its message; all but "limit" and "serverError" offer Reload. */
type Refusal = 'limit' | 'changed' | 'notDraft' | 'notFound' | 'decided' | 'replaced' | 'serverError';

const REFUSALS: Record<string, Refusal> = {
  'criteria.limit': 'limit',
  'positions.changed': 'changed',
  'positions.not-draft': 'notDraft',
  'not-found': 'notFound',
  'criteria-suggestions.decided': 'decided',
  'criteria-suggestions.replaced': 'replaced',
};

const WITH_RELOAD: Refusal[] = ['changed', 'notDraft', 'notFound', 'decided', 'replaced'];

interface CriterionDialogProps {
  position: PositionDetails;
  /** The criterion to edit; none to add one. */
  criterion?: Criterion;
  /**
   * Edit and accept (spec 0014, Requirement 5): the form starts from the engine's suggestion and saving
   * accepts it as the person wrote it. The suggestion itself keeps the engine's words.
   */
  accept?: { suggestion: CriterionSuggestion; onAccepted: (result: AcceptedSuggestion, text: string) => void };
  onClose: () => void;
  /** Saved: the details the change answered and the criterion's text as saved. */
  onSaved: (position: PositionDetails, text: string) => void;
  /** The view was outdated: close and load the position again. */
  onReload: () => void;
}

/**
 * Add criterion / Edit (spec 0009, Requirements 1, 2, 4): a one-line text, the type as a radio group
 * (Required preselected on Add) and the multi-line verifiability note. It sends the position's version;
 * every refusal stays in the dialog, field errors at their field.
 */
export function CriterionDialog({ position, criterion, accept, onClose, onSaved, onReload }: CriterionDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const ids = { text: useId(), type: useId(), note: useId() };
  const start = criterion ?? accept?.suggestion;
  const [values, setValues] = useState<CriterionValues>({ text: start?.text ?? '', type: start?.type ?? 'Required', note: start?.note ?? '' });
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({});
  const [saving, setSaving] = useState(false);
  const [refusal, setRefusal] = useState<{ kind: Refusal; at: number }>();
  const alertRef = useRef<HTMLParagraphElement>(null);
  const formRef = useRef<HTMLFormElement>(null);
  const focusFirstError = useRef(false);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  useEffect(() => {
    if (!focusFirstError.current) return;
    focusFirstError.current = false;
    const first = FIELD_ORDER.find((name) => errors[name]);
    if (first) formRef.current?.querySelector<HTMLElement>(first === 'type' ? '[name="type"]:checked, [name="type"]' : `[name="${first}"]`)?.focus();
  }, [errors]);

  function refused(error: unknown) {
    const code = error instanceof ApiError ? error.code : undefined;
    const found: Partial<Record<FieldName, string>> = {};
    if (error instanceof ApiError && error.status === 400) {
      for (const name of FIELD_ORDER) {
        const fieldCode = error.errors[name]?.[0];
        if (fieldCode) found[name] = FIELD_TEXTS[fieldCode]?.[name] ?? 'criterionDialog.invalid';
      }
    }
    // A 400 naming no field of this form has nothing to show at a field: it falls through to the refusal
    // line below, never silence (review round 1, Info-3).
    if (Object.keys(found).length > 0) {
      focusFirstError.current = true;
      setErrors(found);
      setRefusal(undefined);
    } else if (code === 'criteria.duplicate') {
      focusFirstError.current = true;
      setErrors({ text: 'criterionDialog.duplicate' });
      setRefusal(undefined);
    } else {
      setErrors({});
      setRefusal({ kind: (code && REFUSALS[code]) || 'serverError', at: Date.now() });
    }
  }

  async function save(event: FormEvent) {
    event.preventDefault();
    // A submit starts afresh: the errors of the last one are gone until the server answers (spec 0014, AC-10).
    setErrors({});
    setSaving(true);
    try {
      if (accept) {
        accept.onAccepted(await criteriaSuggestionApi.accept(api, position, accept.suggestion.id, values), values.text.trim());
        return;
      }
      const next = criterion ? await criteriaApi.edit(api, position, criterion.id, values) : await criteriaApi.add(api, position, values);
      onSaved(next, values.text.trim());
    } catch (error) {
      refused(error);
      setSaving(false);
    }
  }

  // Editing a field clears its error: the message no longer speaks about what is there (spec 0014, AC-10).
  const clear = (name: FieldName) => setErrors((previous) => (previous[name] ? { ...previous, [name]: undefined } : previous));
  const set = (name: 'text' | 'note') => (event: { target: { value: string } }) => {
    setValues((previous) => ({ ...previous, [name]: event.target.value }));
    clear(name);
  };
  const describedBy = (name: FieldName, hint: boolean) => [hint ? `${ids[name]}-hint` : null, errors[name] ? `${ids[name]}-error` : null].filter(Boolean).join(' ') || undefined;
  const settled = refusal && refusal.kind !== 'serverError';
  const title = accept ? t('suggestionDialog.title') : criterion ? t('criterionDialog.editTitle') : t('criterionDialog.addTitle');
  const submit = accept ? t('suggestionDialog.accept') : criterion ? t('criterionDialog.save') : t('criterionDialog.add');
  const message = (kind: Refusal) => (accept && kind !== 'limit' ? t(`suggestionDialog.${kind}`) : t(`criterionDialog.${kind}`));
  return (
    <Dialog title={title} onClose={onClose} busy={saving}>
      {refusal && (
        <div className="form-message-row">
          <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
            {message(refusal.kind)}
          </p>
        </div>
      )}
      <form ref={formRef} noValidate onSubmit={(event) => void save(event)} aria-busy={saving} className="dialog-form criterion-form">
        <DialogField id={ids.text} label={t('criterionDialog.text')} hint={t('criterionDialog.textHint')} error={errors.text && t(errors.text)}>
          <input
            id={ids.text}
            name="text"
            type="text"
            autoComplete="off"
            value={values.text}
            onChange={set('text')}
            aria-invalid={errors.text ? true : undefined}
            aria-describedby={describedBy('text', true)}
            data-autofocus
          />
        </DialogField>
        <fieldset className="form-field criterion-type-field" aria-describedby={errors.type ? `${ids.type}-error` : undefined}>
          <legend>{t('criterionDialog.type')}</legend>
          <div className="radio-row">
            {CRITERION_TYPES.map((type) => (
              <label key={type} className="radio-option">
                <input
                  type="radio"
                  name="type"
                  value={type}
                  checked={values.type === type}
                  onChange={() => {
                    setValues((previous) => ({ ...previous, type }));
                    clear('type');
                  }}
                  aria-invalid={errors.type ? true : undefined}
                />
                {t(`criterionType.${type}`)}
              </label>
            ))}
          </div>
          {errors.type && (
            <p id={`${ids.type}-error`} className="field-error">
              {t(errors.type)}
            </p>
          )}
        </fieldset>
        <DialogField id={ids.note} label={t('criterionDialog.note')} hint={t('criterionDialog.noteHint')} error={errors.note && t(errors.note)}>
          <textarea
            id={ids.note}
            name="note"
            rows={4}
            value={values.note}
            onChange={set('note')}
            aria-invalid={errors.note ? true : undefined}
            aria-describedby={describedBy('note', true)}
          />
        </DialogField>
        <div className="dialog-actions">
          <button type="button" className="button-secondary" onClick={onClose} disabled={saving}>
            {t('dialog.cancel')}
          </button>
          {refusal && WITH_RELOAD.includes(refusal.kind) && (
            <button type="button" className="button-primary" onClick={onReload}>
              {t('criterionDialog.reload')}
            </button>
          )}
          {!settled && (
            <button type="submit" className="button-primary" disabled={saving} aria-busy={saving || undefined}>
              {saving ? (accept ? t('suggestionDialog.accepting') : t('criterionDialog.saving')) : submit}
            </button>
          )}
        </div>
      </form>
    </Dialog>
  );
}

/** A label, the control, its hint and its error; the control carries the ids (aria-describedby). */
function DialogField({ id, label, hint, error, children }: { id: string; label: string; hint?: string; error?: string; children: ReactNode }) {
  return (
    <div className="form-field">
      <label htmlFor={id}>{label}</label>
      {children}
      {hint && (
        <p id={`${id}-hint`} className="field-hint">
          {hint}
        </p>
      )}
      {error && (
        <p id={`${id}-error`} className="field-error">
          {error}
        </p>
      )}
    </div>
  );
}
