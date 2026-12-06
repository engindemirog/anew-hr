import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import type { ApplicationStage } from './candidateApi';
import { MOVE_REASON_CODES, MoveReasonFields, NOTE_TEXTS } from './MoveReasonFields';
import { BULK_MAX, moveReasonsFor, nextStage, pipelineApi, type BulkRefusal, type MoveReason, type PipelineCard } from './pipelineApi';

/** Why a bulk move refused one application, by server code (spec 0020, AC-5). */
const REFUSAL_REASONS: Record<string, string> = {
  'applications.changed': 'moveSeveral.reasonChanged',
  'applications.archived': 'moveSeveral.reasonArchived',
  'applications.not-in-stage': 'moveSeveral.reasonNotInStage',
  'applications.retention-ended': 'moveSeveral.reasonRetentionEnded',
  'applications.other-position': 'moveSeveral.reasonOtherPosition',
  'applications.not-found': 'moveSeveral.reasonNotFound',
};

interface MoveSeveralDialogProps {
  positionId: string;
  stage: ApplicationStage;
  /** The column's active applications as the board shows them now; a reload of the board refreshes them here. */
  cards: PipelineCard[];
  onClose: () => void;
  /** Saved: how many moved, and where. */
  onDone: (moved: number, stage: ApplicationStage) => void;
  /** Loads the board again; the dialog stays open with the current column and keeps the choices still there. */
  onReload: () => void;
}

/**
 * Move several (spec 0020, Requirement 4): 1 to 50 active applications of one column one step forward with one
 * reason and an optional note, all or none. Each checkbox is labelled with the masked card; an application whose
 * retention end has passed is unavailable and says why. A refusal lists every application that could not move,
 * focused and announced, and keeps the choices; nothing was changed.
 */
export function MoveSeveralDialog({ positionId, stage, cards, onClose, onDone, onReload }: MoveSeveralDialogProps) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const groupId = useId();
  const to = nextStage(stage)!;
  const [selected, setSelected] = useState<string[]>([]);
  const [reason, setReason] = useState<MoveReason>();
  const [note, setNote] = useState('');
  const [reasonError, setReasonError] = useState<{ at: number }>();
  const [noteError, setNoteError] = useState<{ code: string; at: number }>();
  const [itemsError, setItemsError] = useState<{ at: number }>();
  const [refused, setRefused] = useState<{ list: BulkRefusal[]; at: number }>();
  const [serverError, setServerError] = useState<{ at: number }>();
  const [saving, setSaving] = useState(false);
  const inFlight = useRef(false);
  // Each error gets a new stamp, so the same error after a new submit is focused and announced again.
  const stamp = useRef(0);
  const refusedRef = useRef<HTMLDivElement>(null);
  const alertRef = useRef<HTMLParagraphElement>(null);
  const selectAllRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    if (refused) refusedRef.current?.focus();
  }, [refused]);
  useEffect(() => {
    if (serverError) alertRef.current?.focus();
  }, [serverError]);
  useEffect(() => {
    if (itemsError) selectAllRef.current?.focus();
  }, [itemsError]);

  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  const ordered = [...cards].sort((a, b) => a.appliedAt.localeCompare(b.appliedAt) || a.id.localeCompare(b.id));
  const available = ordered.filter((card) => !card.retentionEnded);
  // A choice whose application left the column (after a reload) no longer counts.
  const chosen = available.filter((card) => selected.includes(card.id));
  const atLimit = chosen.length >= BULK_MAX;
  const none = chosen.length === 0;

  function toggle(id: string, on: boolean) {
    setSelected((current) => (on ? [...current, id] : current.filter((value) => value !== id)));
    setItemsError(undefined);
  }

  async function save(event: FormEvent) {
    event.preventDefault();
    if (inFlight.current) return;
    if (none) {
      setItemsError({ at: ++stamp.current });
      return;
    }
    inFlight.current = true;
    setReasonError(undefined);
    setNoteError(undefined);
    setItemsError(undefined);
    setServerError(undefined);
    setSaving(true);
    try {
      const items = chosen.map((card) => ({ applicationId: card.id, version: card.version }));
      const answer = await pipelineApi.moveSeveral(api, positionId, stage, items, reason ?? null, note);
      onDone(answer.moved, answer.stage);
    } catch (error) {
      const at = ++stamp.current;
      const reasonCode = error instanceof ApiError ? error.errors.reason?.[0] : undefined;
      const noteCode = error instanceof ApiError ? error.errors.note?.[0] : undefined;
      const itemsCode = error instanceof ApiError ? error.errors.items?.[0] : undefined;
      if (error instanceof ApiError && error.code === 'applications.bulk-refused' && error.refused.length > 0) {
        setRefused({ list: error.refused, at });
      } else if ((reasonCode && MOVE_REASON_CODES.has(reasonCode)) || (noteCode && NOTE_TEXTS[noteCode]) || itemsCode) {
        setReasonError(reasonCode && MOVE_REASON_CODES.has(reasonCode) ? { at } : undefined);
        setNoteError(noteCode && NOTE_TEXTS[noteCode] ? { code: noteCode, at } : undefined);
        setItemsError(itemsCode && !reasonCode && !noteCode ? { at } : undefined);
        setRefused(undefined);
      } else {
        setServerError({ at });
      }
      inFlight.current = false;
      setSaving(false);
    }
  }

  const stageName = (value: ApplicationStage) => t(`applicationStage.${value}`);
  const selectable = available.slice(0, BULK_MAX);
  const refusedLine = (item: BulkRefusal) => {
    const why = t(REFUSAL_REASONS[item.code] ?? 'moveSeveral.reasonChanged');
    return item.businessId ? t('moveSeveral.refusedLine', { businessId: item.businessId, reason: why }) : t('moveSeveral.refusedUnknown', { reason: why });
  };

  return (
    <Dialog title={t('moveSeveral.title', { from: stageName(stage), to: stageName(to) })} onClose={onClose} busy={saving}>
      <form noValidate className="dialog-form decision-form move-several-form" onSubmit={(event) => void save(event)}>
        <fieldset className="choice-field move-several-applications" aria-describedby={`${groupId}-count${none ? ` ${groupId}-none` : ''}${atLimit ? ` ${groupId}-limit` : ''}`}>
          <legend>{t('moveSeveral.applications')}</legend>
          <button
            ref={selectAllRef}
            type="button"
            className="button-secondary move-several-select-all"
            data-autofocus
            disabled={saving}
            onClick={() => {
              setSelected(selectable.map((card) => card.id));
              setItemsError(undefined);
            }}
          >
            {t('moveSeveral.selectAll', { count: String(selectable.length) })}
          </button>
          <ul className="move-several-list">
            {ordered.map((card) => {
              const ticked = !card.retentionEnded && selected.includes(card.id);
              const unavailable = card.retentionEnded || (atLimit && !ticked);
              return (
                <li key={card.id}>
                  <label className={`checkbox-option${card.retentionEnded ? ' move-several-unavailable' : ''}`}>
                    <input type="checkbox" checked={ticked} disabled={unavailable || saving} onChange={(event) => toggle(card.id, event.target.checked)} />
                    <span>
                      {t('moveSeveral.option', {
                        businessId: card.candidateBusinessId,
                        profile: t('applications.maskedProfile'),
                        applied: t('pipeline.applied', { date: day(card.appliedAt) }),
                      })}
                    </span>
                    {card.retentionEnded && <span className="move-several-why"> — {t('moveSeveral.retentionEnded')}</span>}
                  </label>
                </li>
              );
            })}
          </ul>
          <p id={`${groupId}-count`} className="field-hint move-several-count" aria-live="polite">
            {t('moveSeveral.selected', { count: String(chosen.length), max: String(BULK_MAX) })}
            {atLimit && (
              <span id={`${groupId}-limit`} className="move-several-limit">
                {' '}
                {t('moveSeveral.atLimit', { max: String(BULK_MAX) })}
              </span>
            )}
          </p>
          {none && (
            <p id={`${groupId}-none`} className={itemsError ? 'field-error' : 'field-hint'}>
              {t('moveSeveral.noneTicked')}
            </p>
          )}
        </fieldset>
        <MoveReasonFields
          reasons={moveReasonsFor(to)}
          reason={reason}
          onReason={(value) => {
            setReason(value);
            setReasonError(undefined);
          }}
          note={note}
          onNote={(value) => {
            setNote(value);
            setNoteError(undefined);
          }}
          reasonError={reasonError}
          noteError={noteError}
          autofocus={false}
        />
        {refused && (
          <div role="alert" tabIndex={-1} ref={refusedRef} className="form-message form-message-error move-several-refused" key={refused.at}>
            <p>{t('moveSeveral.refused')}</p>
            <ul>
              {refused.list.map((item) => (
                <li key={item.applicationId}>{refusedLine(item)}</li>
              ))}
            </ul>
          </div>
        )}
        {serverError && (
          <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={serverError.at}>
            {t('moveSeveral.serverError')}
          </p>
        )}
        <div className="dialog-actions">
          <button type="button" className="button-secondary" disabled={saving} onClick={onClose}>
            {t('dialog.cancel')}
          </button>
          {refused && (
            <button
              type="button"
              className="button-secondary"
              onClick={() => {
                // This button leaves with the refusal: focus goes to the list's first control, never to the page (VERIFY round 1, F-1).
                selectAllRef.current?.focus();
                setRefused(undefined);
                onReload();
              }}
            >
              {t('moveSeveral.reload')}
            </button>
          )}
          <button
            type="submit"
            className="button-primary"
            aria-disabled={saving || none || undefined}
            aria-busy={saving || undefined}
            aria-describedby={none ? `${groupId}-none` : undefined}
          >
            {saving ? t('moveSeveral.moving') : t('moveSeveral.submit', { count: chosen.length })}
          </button>
        </div>
      </form>
    </Dialog>
  );
}
