import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import type { ApplicationStage } from './candidateApi';
import { MOVE_REASON_CODES, MoveReasonFields, NOTE_TEXTS } from './MoveReasonFields';
import {
  ARCHIVE_REASONS,
  moveReasonsFor,
  nextStage,
  pipelineApi,
  RATIONALE_MAX,
  RATIONALE_MIN,
  rationaleLength,
  type ApplicationDetails,
  type ArchiveReason,
  type MoveReason,
} from './pipelineApi';

/** Stands in for a value while its text is translated, so the value can be set apart; no text can hold it. */
const MARK = '\u0001';

/**
 * A translated text with one value kept on a single line (VERIFY round 1, L-1): "#A-0001" never breaks at its
 * hyphen. A "#" written right before the value goes with it. The text stays plain text.
 */
function withUnbroken(text: string, value: string): ReactNode {
  const at = text.indexOf(MARK);
  if (at < 0) return text;
  const hash = text[at - 1] === '#';
  return (
    <>
      {text.slice(0, hash ? at - 1 : at)}
      <span className="unbroken">{(hash ? '#' : '') + value}</span>
      {text.slice(at + MARK.length).split(MARK).join(value)}
    </>
  );
}

/** What the dialog decides: a move to a stage one step away, an archive, or a restore. */
export type Decision = { kind: 'move'; to: ApplicationStage } | { kind: 'archive' } | { kind: 'restore' };

type Refusal = 'changed' | 'transition' | 'archived' | 'notArchived' | 'retentionEnded' | 'serverError';

const RATIONALE_TEXTS: Record<string, string> = {
  'validation.required': 'decisionDialog.rationaleRequired',
  'applications.rationale-too-short': 'decisionDialog.rationaleTooShort',
  'applications.rationale-too-long': 'decisionDialog.rationaleTooLong',
};

const REASON_CODES = new Set(['validation.required', 'applications.reason-invalid']);

const REFUSALS: Record<string, Refusal> = {
  'applications.changed': 'changed',
  'not-found': 'changed',
  'applications.stage-transition': 'transition',
  'applications.stage-invalid': 'transition',
  'applications.archived': 'archived',
  'applications.not-archived': 'notArchived',
  'applications.retention-ended': 'retentionEnded',
};

interface DecisionDialogProps {
  application: ApplicationDetails;
  decision: Decision;
  onClose: () => void;
  /** Saved: the application as it is now, with its new history line. */
  onDone: (application: ApplicationDetails) => void;
  /** The view was outdated or the decision no longer fits: close and load the application again. */
  onReload: () => void;
}

/**
 * Move, archive and restore (spec 0011, Requirements 1–4), as spec 0005's dialog. A step back, an archive and a
 * restore ask for a rationale of 10 to 1000 characters; the archive also asks for a reason. Spec 0020: a forward
 * move asks for a reason from the target stage's list instead, with an optional note (required with Other). It sends the version the screen was loaded with, so
 * a decision on an outdated view is refused as changed meanwhile; every refusal stays in the dialog.
 */
export function DecisionDialog({ application, decision, onClose, onDone, onReload }: DecisionDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const rationaleId = useId();
  const reasonId = useId();
  const [rationale, setRationale] = useState('');
  const [reason, setReason] = useState<ArchiveReason>();
  const [rationaleError, setRationaleError] = useState<{ code: string; at: number }>();
  const [reasonError, setReasonError] = useState<{ at: number }>();
  const [moveReason, setMoveReason] = useState<MoveReason>();
  const [note, setNote] = useState('');
  const [moveReasonError, setMoveReasonError] = useState<{ at: number }>();
  const [noteError, setNoteError] = useState<{ code: string; at: number }>();
  const forward = decision.kind === 'move' && nextStage(application.stage) === decision.to;
  const [saving, setSaving] = useState(false);
  const inFlight = useRef(false);
  const [refusal, setRefusal] = useState<{ kind: Refusal; at: number }>();
  const alertRef = useRef<HTMLParagraphElement>(null);
  const rationaleRef = useRef<HTMLTextAreaElement>(null);
  const firstReasonRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  // After the render that shows the error, so the field is announced with it; the reason comes first on the form.
  useEffect(() => {
    if (reasonError) firstReasonRef.current?.focus();
    else if (rationaleError) rationaleRef.current?.focus();
  }, [reasonError, rationaleError]);

  async function save(event: FormEvent) {
    event.preventDefault();
    // The busy button stays focusable (a disabled one drops focus to the page body), so it is ignored here instead.
    if (inFlight.current) return;
    inFlight.current = true;
    // An earlier field error never stays beside "Saving…" (VERIFY round 1, L-3).
    setRationaleError(undefined);
    setReasonError(undefined);
    setMoveReasonError(undefined);
    setNoteError(undefined);
    setSaving(true);
    try {
      const saved =
        decision.kind === 'move'
          ? forward
            ? await pipelineApi.move(api, application, decision.to, note, moveReason ?? null)
            : await pipelineApi.move(api, application, decision.to, rationale)
          : decision.kind === 'archive'
            ? await pipelineApi.archive(api, application, reason ?? null, rationale)
            : await pipelineApi.restore(api, application, rationale);
      onDone(saved);
    } catch (error) {
      const at = Date.now();
      const fieldCode = error instanceof ApiError ? error.errors.rationale?.[0] : undefined;
      const reasonCode = error instanceof ApiError ? error.errors.reason?.[0] : undefined;
      const code = error instanceof ApiError ? error.code : undefined;
      if (forward && ((fieldCode && NOTE_TEXTS[fieldCode]) || (reasonCode && MOVE_REASON_CODES.has(reasonCode)))) {
        setNoteError(fieldCode && NOTE_TEXTS[fieldCode] ? { code: fieldCode, at } : undefined);
        setMoveReasonError(reasonCode && MOVE_REASON_CODES.has(reasonCode) ? { at } : undefined);
        setRefusal(undefined);
      } else if (!forward && ((fieldCode && RATIONALE_TEXTS[fieldCode]) || (reasonCode && REASON_CODES.has(reasonCode)))) {
        setRationaleError(fieldCode && RATIONALE_TEXTS[fieldCode] ? { code: fieldCode, at } : undefined);
        setReasonError(reasonCode && REASON_CODES.has(reasonCode) ? { at } : undefined);
        setRefusal(undefined);
      } else {
        setRefusal({ kind: (code && REFUSALS[code]) || 'serverError', at });
      }
      inFlight.current = false;
      setSaving(false);
    }
  }

  const stage = (value: ApplicationStage) => t(`applicationStage.${value}`);
  const title =
    decision.kind === 'move'
      ? t('decisionDialog.moveTitle', { stage: stage(decision.to) })
      : decision.kind === 'archive'
        ? withUnbroken(t('decisionDialog.archiveTitle', { businessId: MARK }), application.candidateBusinessId)
        : t('decisionDialog.restoreTitle', { stage: stage(application.stage) });
  const line =
    decision.kind === 'move'
      ? t('decisionDialog.moveLine', { from: stage(application.stage), to: stage(decision.to) })
      : decision.kind === 'archive'
        ? t('decisionDialog.archiveLine', { stage: stage(application.stage) })
        : t('decisionDialog.restoreLine', { stage: stage(application.stage) });
  const settled = refusal !== undefined && refusal.kind !== 'serverError';
  const length = rationaleLength(rationale);
  const describedBy = [`${rationaleId}-hint`, `${rationaleId}-counter`, rationaleError ? `${rationaleId}-error` : null].filter(Boolean).join(' ');
  const [submit, submitting] =
    decision.kind === 'move' ? ['move', 'moving'] : decision.kind === 'archive' ? ['archive', 'archiving'] : ['restore', 'restoring'];

  return (
    <Dialog title={title} onClose={onClose} busy={saving}>
      <form noValidate className="dialog-form decision-form" onSubmit={(event) => void save(event)}>
        <p className="decision-line">{line}</p>
        {!settled && decision.kind === 'archive' && (
          <fieldset className="choice-field" aria-describedby={reasonError ? `${reasonId}-error` : undefined} aria-invalid={reasonError ? true : undefined}>
            <legend>{t('decisionDialog.reason')}</legend>
            <div className="reason-options">
              {ARCHIVE_REASONS.map((value, index) => (
                <label key={value} className="radio-option">
                  <input
                    ref={index === 0 ? firstReasonRef : undefined}
                    type="radio"
                    name="reason"
                    value={value}
                    checked={reason === value}
                    data-autofocus={index === 0 ? true : undefined}
                    onChange={() => {
                      setReason(value);
                      setReasonError(undefined);
                    }}
                  />
                  {t(`archiveReason.${value}`)}
                </label>
              ))}
            </div>
            {reasonError && (
              <p id={`${reasonId}-error`} className="field-error">
                {t('decisionDialog.reasonRequired')}
              </p>
            )}
          </fieldset>
        )}
        {!settled && forward && decision.kind === 'move' && (
          <MoveReasonFields
            reasons={moveReasonsFor(decision.to)}
            reason={moveReason}
            onReason={(value) => {
              setMoveReason(value);
              setMoveReasonError(undefined);
            }}
            note={note}
            onNote={(value) => {
              setNote(value);
              setNoteError(undefined);
            }}
            reasonError={moveReasonError}
            noteError={noteError}
          />
        )}
        {!settled && !forward && (
          <div className="form-field">
            <label htmlFor={rationaleId}>{t('decisionDialog.rationale')}</label>
            <textarea
              ref={rationaleRef}
              id={rationaleId}
              name="rationale"
              rows={5}
              value={rationale}
              data-autofocus={decision.kind === 'archive' ? undefined : true}
              aria-invalid={rationaleError ? true : undefined}
              aria-describedby={describedBy}
              onChange={(event) => {
                setRationale(event.target.value);
                setRationaleError(undefined);
              }}
            />
            <p id={`${rationaleId}-hint`} className="field-hint">
              {t('decisionDialog.rationaleHint')}
            </p>
            <p id={`${rationaleId}-counter`} className="field-hint rationale-counter" aria-live="polite">
              {t('decisionDialog.counter', { count: String(length), max: String(RATIONALE_MAX) })}
            </p>
            {rationaleError && (
              <p id={`${rationaleId}-error`} className="field-error">
                {t(RATIONALE_TEXTS[rationaleError.code], { min: String(RATIONALE_MIN), max: String(RATIONALE_MAX) })}
              </p>
            )}
          </div>
        )}
        {refusal && (
          <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
            {t(`decisionDialog.${refusal.kind}`)}
          </p>
        )}
        <div className="dialog-actions">
          <button type="button" className="button-secondary" disabled={saving} onClick={onClose}>
            {t('dialog.cancel')}
          </button>
          {settled ? (
            <button type="button" className="button-primary" onClick={onReload}>
              {t('decisionDialog.reload')}
            </button>
          ) : (
            <button type="submit" className={decision.kind === 'archive' ? 'button-danger' : 'button-primary'} aria-disabled={saving || undefined} aria-busy={saving || undefined}>
              {saving ? t(`decisionDialog.${submitting}`) : t(`decisionDialog.${submit}`)}
            </button>
          )}
        </div>
      </form>
    </Dialog>
  );
}
