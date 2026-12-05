import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth, type Role } from '../auth/useAuth';
import { ArrowDownIcon, ArrowUpIcon, PlusIcon } from '../shell/icons';
import { criteriaApi } from './criteriaApi';
import { CriterionTypeBadge, MAX_CRITERIA, type Criterion } from './criterionBadges';
import { CriterionDialog } from './CriterionDialog';
import { managesPositions, type PositionDetails } from './positionBadges';
import { RemoveCriterionDialog } from './RemoveCriterionDialog';
import { ReplaceSuggestionsDialog } from './ReplaceSuggestionsDialog';

/** Suggest from posting (spec 0014): offered by the page to HR on a draft. */
export interface SuggestControl {
  /** A request for suggestions is running: the button says so and ignores presses. */
  running: boolean;
  /** Suggestions still to review, which a new answer replaces after a confirmation. */
  pending: number;
  onSuggest: () => void;
}

type Direction = 'up' | 'down';

/** Why a move was refused; the card says so with Reload (spec 0009, User experience: move refused). */
type MoveRefusal = { kind: 'changed' | 'notDraft' | 'moveFailed'; version: number; at: number };

/** Where focus goes once the new list is shown (spec 0009, Accessibility), or the card's heading when the control that had it goes away. */
type FocusTarget = { kind: 'move'; id: string; direction: Direction } | { kind: 'row'; index: number } | { kind: 'add' } | { kind: 'heading' };

interface CriteriaCardProps {
  position: PositionDetails;
  role: Role;
  /** A criteria change was saved: the details it answered, with the new version. */
  onChanged: (position: PositionDetails) => void;
  /** The view was outdated: load the position again. */
  onReload: () => void;
  suggest?: SuggestControl;
}

const MOVE_REFUSALS: Record<string, MoveRefusal['kind']> = {
  'positions.changed': 'changed',
  'criteria.cannot-move': 'changed',
  'not-found': 'changed',
  'positions.not-draft': 'notDraft',
};

/**
 * Position details → Criteria (spec 0009, Requirements 1–7): the criteria in order, drawn like the brief's
 * criterion–evidence rows — the text in bold with its type badge, the verifiability note in muted italic.
 * HR on a draft adds, edits, moves and removes them; everyone else reads.
 */
export function CriteriaCard({ position, role, onChanged, onReload, suggest }: CriteriaCardProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const headingId = useId();
  const limitId = useId();
  const postingId = useId();
  const [dialog, setDialog] = useState<{ kind: 'add' } | { kind: 'edit'; criterion: Criterion } | { kind: 'remove'; criterion: Criterion } | { kind: 'replace'; count: number }>();
  const [moving, setMoving] = useState<string>();
  const [refusal, setRefusal] = useState<MoveRefusal>();
  const [announcement, setAnnouncement] = useState<{ text: string; at: number }>();
  const listRef = useRef<HTMLOListElement>(null);
  const addRef = useRef<HTMLButtonElement>(null);
  const alertRef = useRef<HTMLParagraphElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const focusTarget = useRef<FocusTarget>(undefined);

  const criteria = position.criteria;
  const editable = managesPositions(role) && position.status === 'Draft';
  const atLimit = criteria.length >= MAX_CRITERIA;
  const required = criteria.filter((c) => c.type === 'Required').length;
  const postingEmpty = position.postingText.trim() === '';
  const suggestable = editable && suggest !== undefined;
  // Unavailable with its reason, but kept focusable and announced (as Add criterion at the limit).
  const suggestBlocked = postingEmpty || atLimit;
  const suggestReasons = [postingEmpty ? postingId : null, atLimit ? limitId : null].filter(Boolean).join(' ') || undefined;

  function askForSuggestions() {
    if (!suggest || suggest.running || suggestBlocked) return;
    if (suggest.pending > 0) setDialog({ kind: 'replace', count: suggest.pending });
    else suggest.onSuggest();
  }

  // After the new list is drawn, focus lands where the spec says: on the moved row's button, the next row
  // after a removal, or Add criterion when none is left; after Reload, whose button goes away, on the heading.
  // A passive effect, run after every commit: it comes after the closing dialog's own cleanup, so the page is
  // no longer inert and the focus is not dropped (as User details and Position details do after a dialog;
  // spec 0009, VERIFY round 1, M-1, and review round 2, Low-A).
  useEffect(() => {
    const target = focusTarget.current;
    if (!target) return;
    focusTarget.current = undefined;
    if (target.kind === 'move') {
      const row = listRef.current?.querySelector<HTMLElement>(`[data-criterion="${CSS.escape(target.id)}"]`);
      const other: Direction = target.direction === 'up' ? 'down' : 'up';
      (row?.querySelector<HTMLElement>(`[data-move="${target.direction}"]`) ?? row?.querySelector<HTMLElement>(`[data-move="${other}"]`))?.focus();
    } else if (target.kind === 'row') {
      const rows = listRef.current?.querySelectorAll<HTMLElement>('.criterion-row');
      if (rows && rows.length > 0) rows[Math.min(target.index, rows.length - 1)].focus();
      else addRef.current?.focus();
    } else if (target.kind === 'add') {
      addRef.current?.focus();
    } else {
      headingRef.current?.focus();
    }
  });

  // A refusal speaks about the version it was refused on: once a newer position is shown it no longer
  // applies, so it is not shown (spec 0009, review round 1, Low-1).
  const shownRefusal = refusal?.version === position.version ? refusal : undefined;

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  const announce = (text: string) => setAnnouncement((previous) => ({ text, at: (previous?.at ?? 0) + 1 }));

  async function move(criterion: Criterion, direction: Direction) {
    if (moving) return;
    setMoving(criterion.id);
    setRefusal(undefined);
    try {
      const next = await criteriaApi.move(api, position, criterion.id, direction);
      focusTarget.current = { kind: 'move', id: criterion.id, direction };
      const place = next.criteria.findIndex((c) => c.id === criterion.id) + 1;
      announce(t('criteria.moved', { text: criterion.text, place: String(place) }));
      onChanged(next);
    } catch (error) {
      const code = error instanceof ApiError ? error.code : undefined;
      const kind = (code && MOVE_REFUSALS[code]) || 'moveFailed';
      setRefusal((previous) => ({ kind, version: position.version, at: (previous?.at ?? 0) + 1 }));
    } finally {
      setMoving(undefined);
    }
  }

  const counts = criteria.length > 0 ? t('criteria.counts', { total: String(criteria.length), required: String(required), preferred: String(criteria.length - required) }) : undefined;

  return (
    <section className="card criteria-card" aria-labelledby={headingId}>
      <div className="criteria-card-header">
        <h3 id={headingId} tabIndex={-1} ref={headingRef} className="card-title criteria-card-title">
          {t('criteria.heading')}
          {counts && (
            <>
              {' · '}
              <span className="criteria-counts">{counts}</span>
            </>
          )}
        </h3>
        {editable && (
          <div className="criteria-card-actions">
            {suggestable && (
              <button
                type="button"
                className="button-secondary button-inline criteria-suggest"
                aria-disabled={suggestBlocked || suggest.running || undefined}
                aria-busy={suggest.running || undefined}
                aria-describedby={suggestReasons}
                onClick={askForSuggestions}
              >
                {suggest.running ? t('suggestions.running') : t('suggestions.suggest')}
              </button>
            )}
            <button
              ref={addRef}
              type="button"
              className="button-primary button-inline criteria-add"
              aria-disabled={atLimit || undefined}
              aria-describedby={atLimit ? limitId : undefined}
              onClick={() => {
                if (!atLimit) setDialog({ kind: 'add' });
              }}
            >
              <PlusIcon />
              {t('criteria.add')}
            </button>
          </div>
        )}
      </div>
      <div role="status" aria-live="polite" className="criteria-status">
        {announcement && (
          <span className="visually-hidden" key={announcement.at}>
            {announcement.text}
          </span>
        )}
      </div>
      {editable && atLimit && (
        <p id={limitId} className="criteria-line">
          {t('criteria.limitReached')}
        </p>
      )}
      {suggestable && postingEmpty && (
        <p id={postingId} className="criteria-line">
          {t('suggestions.postingEmpty')}
        </p>
      )}
      {managesPositions(role) && position.status !== 'Draft' && <p className="criteria-line">{t('criteria.fixed')}</p>}
      {shownRefusal && (
        <div className="criteria-refusal form-message-row">
          <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={shownRefusal.at}>
            {t(`criteria.${shownRefusal.kind}`)}
          </p>
          {shownRefusal.kind !== 'moveFailed' && (
            <button
              type="button"
              className="button-secondary"
              onClick={() => {
                focusTarget.current = { kind: 'heading' };
                setRefusal(undefined);
                onReload();
              }}
            >
              {t('criteria.reload')}
            </button>
          )}
        </div>
      )}
      {criteria.length === 0 ? (
        editable ? (
          <div className="criteria-empty">
            <p className="criteria-empty-title">{t('criteria.emptyTitle')}</p>
            <p>{t('criteria.emptyBody')}</p>
          </div>
        ) : (
          <p className="criteria-empty">{t('criteria.emptyReadOnly')}</p>
        )
      ) : (
        <ol ref={listRef} className="criteria-list" aria-labelledby={headingId}>
          {criteria.map((criterion, index) => (
            <li key={criterion.id} className="criterion-row" data-criterion={criterion.id} tabIndex={-1} aria-busy={moving === criterion.id || undefined}>
              <div className="criterion-main">
                {/* Plain text in text nodes: markup shows as written, never interpreted; its language is unknown (BR-12b, BR-12c). */}
                <span className="criterion-text">{criterion.text}</span> <CriterionTypeBadge type={criterion.type} />
                {criterion.fromSuggestion && <span className="criterion-origin">{t('suggestions.fromSuggestion')}</span>}
              </div>
              <p className="criterion-note">{criterion.note}</p>
              {editable && (
                <div role="group" aria-label={t('criteria.rowActions', { text: criterion.text })} className="criterion-actions">
                  {index > 0 && (
                    <button
                      type="button"
                      className="button-secondary criterion-move"
                      data-move="up"
                      aria-label={t('criteria.moveUp', { text: criterion.text })}
                      title={t('criteria.moveUpShort')}
                      aria-disabled={moving ? true : undefined}
                      onClick={() => void move(criterion, 'up')}
                    >
                      <ArrowUpIcon />
                    </button>
                  )}
                  {index < criteria.length - 1 && (
                    <button
                      type="button"
                      className="button-secondary criterion-move"
                      data-move="down"
                      aria-label={t('criteria.moveDown', { text: criterion.text })}
                      title={t('criteria.moveDownShort')}
                      aria-disabled={moving ? true : undefined}
                      onClick={() => void move(criterion, 'down')}
                    >
                      <ArrowDownIcon />
                    </button>
                  )}
                  <button
                    type="button"
                    className="button-secondary criterion-edit"
                    aria-label={t('criteria.editLabel', { text: criterion.text })}
                    aria-disabled={moving ? true : undefined}
                    onClick={() => {
                      if (!moving) setDialog({ kind: 'edit', criterion });
                    }}
                  >
                    {t('criteria.edit')}
                  </button>
                  <button
                    type="button"
                    className="button-danger criterion-remove"
                    aria-label={t('criteria.removeLabel', { text: criterion.text })}
                    aria-disabled={moving ? true : undefined}
                    onClick={() => {
                      if (!moving) setDialog({ kind: 'remove', criterion });
                    }}
                  >
                    {t('criteria.remove')}
                  </button>
                </div>
              )}
            </li>
          ))}
        </ol>
      )}
      {(dialog?.kind === 'add' || dialog?.kind === 'edit') && (
        <CriterionDialog
          position={position}
          criterion={dialog.kind === 'edit' ? dialog.criterion : undefined}
          onClose={() => setDialog(undefined)}
          onSaved={(next, text) => {
            announce(t(dialog.kind === 'add' ? 'criteria.added' : 'criteria.saved', { text }));
            setDialog(undefined);
            onChanged(next);
          }}
          onReload={() => {
            setDialog(undefined);
            onReload();
          }}
        />
      )}
      {dialog?.kind === 'replace' && (
        <ReplaceSuggestionsDialog
          count={dialog.count}
          onCancel={() => setDialog(undefined)}
          onConfirm={() => {
            setDialog(undefined);
            suggest?.onSuggest();
          }}
        />
      )}
      {dialog?.kind === 'remove' && (
        <RemoveCriterionDialog
          position={position}
          criterion={dialog.criterion}
          onClose={() => setDialog(undefined)}
          onRemoved={(next) => {
            const index = criteria.findIndex((c) => c.id === dialog.criterion.id);
            focusTarget.current = next.criteria.length > 0 ? { kind: 'row', index } : { kind: 'add' };
            announce(t('criteria.removed', { text: dialog.criterion.text }));
            setDialog(undefined);
            onChanged(next);
          }}
          onReload={() => {
            setDialog(undefined);
            onReload();
          }}
        />
      )}
    </section>
  );
}
