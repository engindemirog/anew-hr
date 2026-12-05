import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { candidateApi, type CandidateDetails } from './candidateApi';
import { BusinessId, POSITIONS_URL, type PositionListItem } from './positionBadges';

type Refusal = 'notOpen' | 'alreadyApplied' | 'retentionEnded' | 'notFound' | 'serverError';

const REFUSALS: Record<string, Refusal> = {
  'applications.position-not-open': 'notOpen',
  'applications.already-applied': 'alreadyApplied',
  'applications.retention-ended': 'retentionEnded',
  'not-found': 'notFound',
};

type ListState = { kind: 'loading' } | { kind: 'loaded'; positions: PositionListItem[] } | { kind: 'error' };

interface AddToPositionDialogProps {
  candidate: CandidateDetails;
  onClose: () => void;
  /** The application was added: the candidate as it is now, and the position it was added to. */
  onDone: (candidate: CandidateDetails, position: PositionListItem) => void;
}

/**
 * Add to position (spec 0010, Requirement 6): the organization's Open positions, by id and title (the
 * positions list, filtered here: no new endpoint). With none open it says so and offers no Add.
 */
export function AddToPositionDialog({ candidate, onClose, onDone }: AddToPositionDialogProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const legendId = useId();
  const errorId = useId();
  const [list, setList] = useState<ListState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [chosen, setChosen] = useState<string>();
  const [missing, setMissing] = useState<{ at: number }>();
  const [saving, setSaving] = useState(false);
  const [refusal, setRefusal] = useState<{ kind: Refusal; at: number }>();
  const alertRef = useRef<HTMLParagraphElement>(null);
  const groupRef = useRef<HTMLFieldSetElement>(null);

  useEffect(() => {
    let current = true;
    api
      .request<{ positions: PositionListItem[] }>(POSITIONS_URL)
      .then((body) => {
        if (current) setList({ kind: 'loaded', positions: body.positions.filter((p) => p.status === 'Open') });
      })
      .catch(() => {
        if (current) setList({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, attempt]);

  useEffect(() => {
    if (refusal) alertRef.current?.focus();
  }, [refusal]);

  // The dialog opens while the list loads, focus on its first control; once the choices are shown the first
  // one takes it, so arrows choose and Enter adds (spec 0010, Accessibility).
  const loadedChoices = list.kind === 'loaded' && list.positions.length > 0;
  useEffect(() => {
    if (loadedChoices) groupRef.current?.querySelector<HTMLInputElement>('input')?.focus();
  }, [loadedChoices]);

  // After the render that shows "choose a position", so the group is announced with it (review round 1, Low-2).
  useEffect(() => {
    if (missing) groupRef.current?.querySelector<HTMLInputElement>('input')?.focus();
  }, [missing]);

  async function add(event: FormEvent) {
    event.preventDefault();
    const position = list.kind === 'loaded' ? list.positions.find((p) => p.id === chosen) : undefined;
    if (!position) {
      setMissing({ at: Date.now() });
      return;
    }
    setSaving(true);
    try {
      onDone(await candidateApi.addApplication(api, candidate.id, position.id), position);
    } catch (error) {
      const code = error instanceof ApiError ? error.code : undefined;
      setRefusal({ kind: (code && REFUSALS[code]) || 'serverError', at: Date.now() });
      setSaving(false);
    }
  }

  const positions = list.kind === 'loaded' ? list.positions : [];
  const canAdd = list.kind === 'loaded' && positions.length > 0 && refusal?.kind !== 'retentionEnded';
  return (
    <Dialog title={t('addToPosition.title', { businessId: candidate.businessId })} onClose={onClose} busy={saving}>
      <form noValidate className="dialog-form" onSubmit={(event) => void add(event)}>
        <div role="status" aria-live="polite">
          {list.kind === 'loading' && <p>{t('addToPosition.loading')}</p>}
          {list.kind === 'error' && <p className="form-message form-message-error">{t('addToPosition.error')}</p>}
          {list.kind === 'loaded' && positions.length === 0 && <p className="state-card state-card-tinted">{t('addToPosition.none')}</p>}
        </div>
        {list.kind === 'error' && (
          <button
            type="button"
            className="button-secondary"
            onClick={() => {
              setList({ kind: 'loading' });
              setAttempt((value) => value + 1);
            }}
          >
            {t('addToPosition.retry')}
          </button>
        )}
        {list.kind === 'loaded' && positions.length > 0 && (
          <fieldset ref={groupRef} className="choice-field position-choices" aria-labelledby={legendId} aria-describedby={missing ? errorId : undefined}>
            <legend id={legendId}>{t('addToPosition.legend')}</legend>
            {positions.map((position) => (
              <label key={position.id} className="position-choice">
                <input
                  type="radio"
                  name="positionId"
                  value={position.id}
                  checked={chosen === position.id}
                  aria-invalid={missing ? true : undefined}
                  onChange={() => {
                    setChosen(position.id);
                    setMissing(undefined);
                  }}
                />
                <BusinessId value={position.businessId} />{' '}
                {/* A title is plain text: markup shows as written. */}
                <span className="position-choice-title">{position.title}</span>
              </label>
            ))}
            {missing && (
              <p id={errorId} className="field-error">
                {t('addToPosition.choose')}
              </p>
            )}
          </fieldset>
        )}
        {refusal && (
          <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={refusal.at}>
            {t(`addToPosition.${refusal.kind}`, { businessId: candidate.businessId })}
          </p>
        )}
        <div className="dialog-actions">
          <button type="button" className="button-secondary" disabled={saving} onClick={onClose}>
            {canAdd ? t('dialog.cancel') : t('addToPosition.close')}
          </button>
          {canAdd && (
            <button type="submit" className="button-primary" disabled={saving} aria-busy={saving || undefined}>
              {saving ? t('addToPosition.adding') : t('addToPosition.add')}
            </button>
          )}
        </div>
      </form>
    </Dialog>
  );
}
