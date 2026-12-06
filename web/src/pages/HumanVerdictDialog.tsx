import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { matchApi, NOTE_MAX, NOTE_MIN, noteLength, VERDICTS, type MatchAssessmentView, type MatchRow, type Verdict } from './matchApi';
import { VerdictPill } from './verdictBadges';

type Refusal = 'changed' | 'retentionEnded' | 'serverError';

const REFUSALS: Record<string, Refusal> = {
  'match.changed': 'changed',
  'match.retention-ended': 'retentionEnded',
  'not-found': 'changed',
};

interface HumanVerdictDialogProps {
  assessmentId: string;
  row: MatchRow;
  onClose: () => void;
  /** Saved: the card as it is now, the row with its human verdict. */
  onDone: (view: MatchAssessmentView) => void;
  /** The assessment shown is no longer the newest, or its evidence is gone: close and load the card again. */
  onReload: () => void;
}

/**
 * Record human verdict (spec 0016, Requirement 7), as spec 0005's dialog: the criterion and the engine's verdict read
 * only, the person's verdict as a radio group of three, and a note of 10 to 1000 characters. The engine's verdict stays
 * as it was; both are kept. Every refusal stays in the dialog; focus returns to the row's button on close.
 */
export function HumanVerdictDialog({ assessmentId, row, onClose, onDone, onReload }: HumanVerdictDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const noteId = useId();
  const verdictId = useId();
  const [verdict, setVerdict] = useState<Verdict>();
  const [note, setNote] = useState('');
  const [verdictError, setVerdictError] = useState<{ at: number }>();
  const [noteError, setNoteError] = useState<{ at: number }>();
  const [refusal, setRefusal] = useState<{ kind: Refusal; at: number }>();
  const [saving, setSaving] = useState(false);
  const inFlight = useRef(false);
  const alertRef = useRef<HTMLParagraphElement>(null);
  const noteRef = useRef<HTMLTextAreaElement>(null);
  const firstVerdictRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  // After the render that shows the error, so the field is announced with it; the verdict comes first on the form.
  useEffect(() => {
    if (verdictError) firstVerdictRef.current?.focus();
    else if (noteError) noteRef.current?.focus();
  }, [verdictError, noteError]);

  async function save(event: FormEvent) {
    event.preventDefault();
    if (inFlight.current) return;
    inFlight.current = true;
    setVerdictError(undefined);
    setNoteError(undefined);
    setSaving(true);
    try {
      onDone(await matchApi.recordHumanVerdict(api, assessmentId, row.criterionId, verdict ?? null, note));
    } catch (error) {
      const at = Date.now();
      const errors = error instanceof ApiError ? error.errors : {};
      const code = error instanceof ApiError ? error.code : undefined;
      if (errors.verdict || errors.note) {
        setVerdictError(errors.verdict ? { at } : undefined);
        setNoteError(errors.note ? { at } : undefined);
        setRefusal(undefined);
      } else {
        setRefusal({ kind: (code && REFUSALS[code]) || 'serverError', at });
      }
      inFlight.current = false;
      setSaving(false);
    }
  }

  const settled = refusal !== undefined && refusal.kind !== 'serverError';
  const describedBy = [`${noteId}-hint`, `${noteId}-counter`, noteError ? `${noteId}-error` : null].filter(Boolean).join(' ');

  return (
    <Dialog title={t('match.dialogTitle')} onClose={onClose} busy={saving}>
      <form noValidate className="dialog-form human-verdict-form" onSubmit={(event) => void save(event)}>
        <dl className="human-verdict-facts">
          <div>
            <dt>{t('match.dialogCriterion')}</dt>
            <dd className="human-verdict-criterion">{row.criterionText}</dd>
          </div>
          <div>
            <dt>{t('match.dialogEngineVerdict')}</dt>
            <dd>
              <VerdictPill verdict={row.verdict} />
            </dd>
          </div>
        </dl>
        {!settled && (
          <fieldset className="choice-field" aria-describedby={verdictError ? `${verdictId}-error` : undefined} aria-invalid={verdictError ? true : undefined}>
            <legend>{t('match.dialogVerdict')}</legend>
            <div className="reason-options">
              {VERDICTS.map((value, index) => (
                <label key={value} className="radio-option">
                  <input
                    ref={index === 0 ? firstVerdictRef : undefined}
                    type="radio"
                    name="verdict"
                    value={value}
                    checked={verdict === value}
                    data-autofocus={index === 0 ? true : undefined}
                    onChange={() => {
                      setVerdict(value);
                      setVerdictError(undefined);
                    }}
                  />
                  {t(`match.verdictChoice.${value}`)}
                </label>
              ))}
            </div>
            {verdictError && (
              <p id={`${verdictId}-error`} className="field-error">
                {t('match.verdictRequired')}
              </p>
            )}
          </fieldset>
        )}
        {!settled && (
          <div className="form-field">
            <label htmlFor={noteId}>{t('match.dialogNote')}</label>
            <textarea
              ref={noteRef}
              id={noteId}
              name="note"
              rows={5}
              value={note}
              aria-invalid={noteError ? true : undefined}
              aria-describedby={describedBy}
              onChange={(event) => {
                setNote(event.target.value);
                setNoteError(undefined);
              }}
            />
            <p id={`${noteId}-hint`} className="field-hint">
              {t('match.dialogNoteHint')} {t('match.dialogNotePrivacy')}
            </p>
            <p id={`${noteId}-counter`} className="field-hint rationale-counter" aria-live="polite">
              {t('decisionDialog.counter', { count: String(noteLength(note)), max: String(NOTE_MAX) })}
            </p>
            {noteError && (
              <p id={`${noteId}-error`} className="field-error">
                {t('match.noteLength', { min: String(NOTE_MIN), max: String(NOTE_MAX) })}
              </p>
            )}
          </div>
        )}
        {refusal && (
          <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
            {t(`match.dialogRefused.${refusal.kind}`)}
          </p>
        )}
        <div className="dialog-actions">
          <button type="button" className="button-secondary" disabled={saving} onClick={onClose}>
            {t('dialog.cancel')}
          </button>
          {settled ? (
            <button type="button" className="button-primary" onClick={onReload}>
              {t('match.reload')}
            </button>
          ) : (
            <button type="submit" className="button-primary" aria-disabled={saving || undefined} aria-busy={saving || undefined}>
              {saving ? t('match.saving') : t('match.save')}
            </button>
          )}
        </div>
      </form>
    </Dialog>
  );
}
