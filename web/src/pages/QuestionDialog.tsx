import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { CriterionTypeBadge } from './criterionBadges';
import {
  actionRefusalOf,
  kitApi,
  LISTEN_FOR_MAX,
  LISTEN_FOR_MIN,
  QUESTION_MAX,
  QUESTION_MIN,
  textLength,
  type InterviewKitView,
  type KitActionRefusal,
  type KitCriterion,
  type KitSuggestion,
} from './kitApi';

type FieldName = 'criterionId' | 'question' | 'listenFor';
const FIELD_ORDER: FieldName[] = ['criterionId', 'question', 'listenFor'];

/** Each field's text for a server code; any other code on a field is its length text. */
const FIELD_TEXTS: Record<string, string> = {
  'kit.criterion-required': 'kit.dialog.criterionRequired',
  'kit.line-break': 'kit.dialog.lineBreak',
};

interface QuestionDialogProps {
  applicationId: string;
  /** Add question: every criterion of the position, to pick from. */
  criteria: KitCriterion[];
  /** Edit and accept: the suggestion and its criterion (read-only); the form starts from the engine's words. */
  accept?: { suggestion: KitSuggestion; criterion: KitCriterion };
  onClose: () => void;
  /** Saved: the kit as it is now, and the question as saved. */
  onSaved: (view: InterviewKitView, question: string) => void;
  /** The view was outdated: close and load the kit again. */
  onReload: () => void;
}

/**
 * Add question / Edit and accept (spec 0018, Requirement 6), as spec 0005's dialog: the criterion (a picker when
 * adding, read-only when editing), the question (10–500 characters, one line) and the listen-for line (10–300; optional
 * when adding), each with its counter, and the privacy reminder. Field errors stay at their field; every refusal stays
 * in the dialog; focus returns to the opener on close.
 */
export function QuestionDialog({ applicationId, criteria, accept, onClose, onSaved, onReload }: QuestionDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const ids = { criterionId: useId(), question: useId(), listenFor: useId() };
  const [criterionId, setCriterionId] = useState(accept?.criterion.criterionId ?? '');
  const [question, setQuestion] = useState(accept?.suggestion.question ?? '');
  const [listenFor, setListenFor] = useState(accept?.suggestion.listenFor ?? '');
  const [errors, setErrors] = useState<{ fields: Partial<Record<FieldName, string>>; at: number }>({ fields: {}, at: 0 });
  const [refusal, setRefusal] = useState<{ kind: KitActionRefusal; at: number }>();
  const [saving, setSaving] = useState(false);
  const inFlight = useRef(false);
  const alertRef = useRef<HTMLParagraphElement>(null);
  const formRef = useRef<HTMLFormElement>(null);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  // After the render that shows the errors, so the field is announced with its error.
  useEffect(() => {
    const first = FIELD_ORDER.find((name) => errors.fields[name]);
    if (first) formRef.current?.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
  }, [errors]);

  const lengthText = (name: FieldName) =>
    name === 'listenFor'
      ? t('kit.dialog.length', { min: String(LISTEN_FOR_MIN), max: String(LISTEN_FOR_MAX) })
      : t('kit.dialog.length', { min: String(QUESTION_MIN), max: String(QUESTION_MAX) });

  async function save(event: FormEvent) {
    event.preventDefault();
    if (inFlight.current) return;
    inFlight.current = true;
    setSaving(true);
    try {
      const view = accept
        ? await kitApi.accept(api, accept.suggestion.id, { question, listenFor })
        : await kitApi.add(api, applicationId, { criterionId: criterionId || null, question, listenFor });
      onSaved(view, question.trim());
    } catch (error) {
      const at = Date.now();
      const fieldErrors = error instanceof ApiError ? error.errors : {};
      const fields: Partial<Record<FieldName, string>> = {};
      for (const name of FIELD_ORDER) {
        const code = fieldErrors[name]?.[0];
        if (code) fields[name] = FIELD_TEXTS[code] ? t(FIELD_TEXTS[code]) : lengthText(name);
      }
      if (Object.keys(fields).length > 0) {
        setErrors({ fields, at });
        setRefusal(undefined);
      } else {
        setErrors({ fields: {}, at });
        setRefusal({ kind: actionRefusalOf(error), at });
      }
      inFlight.current = false;
      setSaving(false);
    }
  }

  const settled = refusal !== undefined && refusal.kind !== 'serverError' && refusal.kind !== 'full';
  const describedBy = (name: FieldName, extra: string[]) => [...extra, errors.fields[name] ? `${ids[name]}-error` : null].filter(Boolean).join(' ') || undefined;
  const clear = (name: FieldName) => setErrors((previous) => ({ ...previous, fields: { ...previous.fields, [name]: undefined } }));
  const fieldError = (name: FieldName) =>
    errors.fields[name] && (
      <p id={`${ids[name]}-error`} className="field-error">
        {errors.fields[name]}
      </p>
    );

  return (
    <Dialog title={accept ? t('kit.dialog.acceptTitle') : t('kit.dialog.addTitle')} onClose={onClose} busy={saving}>
      <form ref={formRef} noValidate className="dialog-form question-form" onSubmit={(event) => void save(event)}>
        {accept ? (
          <dl className="human-verdict-facts">
            <div>
              <dt>{t('kit.dialog.criterion')}</dt>
              <dd className="human-verdict-criterion">
                {accept.criterion.text} <CriterionTypeBadge type={accept.criterion.type} />
              </dd>
            </div>
          </dl>
        ) : (
          !settled && (
            <div className="form-field">
              <label htmlFor={ids.criterionId}>{t('kit.dialog.criterion')}</label>
              <select
                id={ids.criterionId}
                name="criterionId"
                value={criterionId}
                data-autofocus
                aria-invalid={errors.fields.criterionId ? true : undefined}
                aria-describedby={describedBy('criterionId', [])}
                onChange={(event) => {
                  setCriterionId(event.target.value);
                  clear('criterionId');
                }}
              >
                <option value="">{t('kit.dialog.criterionChoose')}</option>
                {criteria.map((criterion) => (
                  <option key={criterion.criterionId} value={criterion.criterionId}>
                    {criterion.text}
                  </option>
                ))}
              </select>
              {fieldError('criterionId')}
            </div>
          )
        )}
        {!settled && (
          <div className="form-field">
            <label htmlFor={ids.question}>{t('kit.dialog.question')}</label>
            <textarea
              id={ids.question}
              name="question"
              rows={3}
              value={question}
              data-autofocus={accept ? true : undefined}
              aria-invalid={errors.fields.question ? true : undefined}
              aria-describedby={describedBy('question', [`${ids.question}-hint`, `${ids.question}-counter`])}
              onChange={(event) => {
                setQuestion(event.target.value);
                clear('question');
              }}
            />
            <p id={`${ids.question}-hint`} className="field-hint">
              {t('kit.dialog.questionHint', { min: String(QUESTION_MIN), max: String(QUESTION_MAX) })}
            </p>
            <p id={`${ids.question}-counter`} className="field-hint rationale-counter" aria-live="polite">
              {t('decisionDialog.counter', { count: String(textLength(question)), max: String(QUESTION_MAX) })}
            </p>
            {fieldError('question')}
          </div>
        )}
        {!settled && (
          <div className="form-field">
            <label htmlFor={ids.listenFor}>{accept ? t('kit.dialog.listenFor') : t('kit.dialog.listenForOptional')}</label>
            <textarea
              id={ids.listenFor}
              name="listenFor"
              rows={2}
              value={listenFor}
              aria-invalid={errors.fields.listenFor ? true : undefined}
              aria-describedby={describedBy('listenFor', [`${ids.listenFor}-hint`, `${ids.listenFor}-counter`])}
              onChange={(event) => {
                setListenFor(event.target.value);
                clear('listenFor');
              }}
            />
            <p id={`${ids.listenFor}-hint`} className="field-hint">
              {t('kit.dialog.listenForHint', { min: String(LISTEN_FOR_MIN), max: String(LISTEN_FOR_MAX) })}
            </p>
            <p id={`${ids.listenFor}-counter`} className="field-hint rationale-counter" aria-live="polite">
              {t('decisionDialog.counter', { count: String(textLength(listenFor)), max: String(LISTEN_FOR_MAX) })}
            </p>
            {fieldError('listenFor')}
          </div>
        )}
        {!settled && <p className="field-hint question-privacy">{t('kit.dialog.privacy')}</p>}
        {refusal && (
          <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
            {t(`kit.dialog.refused.${refusal.kind}`)}
          </p>
        )}
        <div className="dialog-actions">
          <button type="button" className="button-secondary" disabled={saving} onClick={onClose}>
            {t('dialog.cancel')}
          </button>
          {settled ? (
            <button type="button" className="button-primary" onClick={onReload}>
              {t('kit.reload')}
            </button>
          ) : (
            <button type="submit" className="button-primary" aria-disabled={saving || undefined} aria-busy={saving || undefined}>
              {saving ? t('kit.dialog.saving') : t('kit.dialog.save')}
            </button>
          )}
        </div>
      </form>
    </Dialog>
  );
}
