import { useEffect, useId, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { RATIONALE_MAX, RATIONALE_MIN, rationaleLength, type MoveReason } from './pipelineApi';

/** The note's error texts by server code (spec 0020): Other without a note, or a note out of bounds. */
export const NOTE_TEXTS: Record<string, string> = {
  'applications.note-required': 'moveDialog.noteRequired',
  'applications.rationale-too-short': 'decisionDialog.rationaleTooShort',
  'applications.rationale-too-long': 'decisionDialog.rationaleTooLong',
};

/** The reason codes the reason group answers with "Choose a reason." */
export const MOVE_REASON_CODES = new Set(['validation.required', 'applications.reason-required', 'applications.reason-invalid', 'applications.reason-not-allowed']);

interface MoveReasonFieldsProps {
  reasons: MoveReason[];
  reason: MoveReason | undefined;
  onReason: (reason: MoveReason) => void;
  note: string;
  onNote: (note: string) => void;
  /** The reason error, with the time it was set: a new error focuses the group again. */
  reasonError: { at: number } | undefined;
  /** The note error's server code, with the time it was set. */
  noteError: { code: string; at: number } | undefined;
  /** Whether the first radio takes the dialog's first focus. */
  autofocus?: boolean;
}

/**
 * A forward move's reason and note (spec 0020): a radio group with a legend over the target stage's reasons, none
 * chosen; then the note, optional, and required (its label and state announced) once Other is chosen. The note is
 * counted as the server counts it; a note error focuses the note, a reason error the first radio.
 */
export function MoveReasonFields({ reasons, reason, onReason, note, onNote, reasonError, noteError, autofocus = true }: MoveReasonFieldsProps) {
  const { t } = useTranslation();
  const reasonId = useId();
  const noteId = useId();
  const firstReasonRef = useRef<HTMLInputElement>(null);
  const noteRef = useRef<HTMLTextAreaElement>(null);
  const required = reason === 'Other';

  useEffect(() => {
    if (reasonError) firstReasonRef.current?.focus();
    else if (noteError) noteRef.current?.focus();
  }, [reasonError, noteError]);

  const describedBy = [`${noteId}-hint`, `${noteId}-counter`, noteError ? `${noteId}-error` : null].filter(Boolean).join(' ');
  return (
    <>
      <fieldset className="choice-field" aria-describedby={reasonError ? `${reasonId}-error` : undefined} aria-invalid={reasonError ? true : undefined}>
        <legend>{t('decisionDialog.reason')}</legend>
        <div className="reason-options">
          {reasons.map((value, index) => (
            <label key={value} className="radio-option">
              <input
                ref={index === 0 ? firstReasonRef : undefined}
                type="radio"
                name="moveReason"
                value={value}
                checked={reason === value}
                data-autofocus={autofocus && index === 0 ? true : undefined}
                onChange={() => onReason(value)}
              />
              {t(`moveReason.${value}`)}
            </label>
          ))}
        </div>
        {reasonError && (
          <p id={`${reasonId}-error`} className="field-error">
            {t('decisionDialog.reasonRequired')}
          </p>
        )}
      </fieldset>
      <div className="form-field">
        <label htmlFor={noteId}>{required ? t('moveDialog.note') : t('moveDialog.noteOptional')}</label>
        <textarea
          ref={noteRef}
          id={noteId}
          name="note"
          rows={4}
          value={note}
          required={required}
          aria-required={required || undefined}
          aria-invalid={noteError ? true : undefined}
          aria-describedby={describedBy}
          onChange={(event) => onNote(event.target.value)}
        />
        <p id={`${noteId}-hint`} className="field-hint">
          {t('decisionDialog.rationaleHint')}
        </p>
        <p id={`${noteId}-counter`} className="field-hint rationale-counter" aria-live="polite">
          {t('decisionDialog.counter', { count: String(rationaleLength(note)), max: String(RATIONALE_MAX) })}
        </p>
        {noteError && (
          <p id={`${noteId}-error`} className="field-error">
            {t(NOTE_TEXTS[noteError.code], { min: String(RATIONALE_MIN), max: String(RATIONALE_MAX) })}
          </p>
        )}
      </div>
    </>
  );
}
