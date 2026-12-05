import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth, type Role } from '../auth/useAuth';
import { ApplicationsCard } from './ApplicationsCard';
import { CriteriaCard } from './CriteriaCard';
import { pendingOf, useCriteriaSuggestions } from './criteriaSuggestionApi';
import { BusinessId, managesPositions, PositionStatusBadge, POSITIONS_URL, type PositionDetails } from './positionBadges';
import { PositionStatusDialog, type StatusChange } from './PositionStatusDialog';
import { SuggestionsCard } from './SuggestionsCard';

type DetailsState = { kind: 'loading' } | { kind: 'loaded'; position: PositionDetails } | { kind: 'error' } | { kind: 'not-found' } | { kind: 'forbidden' };

/**
 * Recruiting → Position details (spec 0008, Requirements 4–6): the details card, the posting text as
 * written, and for HR the actions its status allows. A Hiring Manager reads it, with no action. Below
 * them, the position's criteria (spec 0009).
 */
export function PositionDetailsPage({ role }: { role: Role }) {
  const { id = '' } = useParams();
  // One screen per position (spec 0014, review round 1, L-3): moving to another position on the same route (back,
  // forward) starts afresh. The old screen unmounts, which cancels its running request for suggestions, and no state
  // of one position (loaded details, dialogs, the suggestions card) is ever shown under another's id.
  return <PositionDetailsScreen key={id} id={id} role={role} />;
}

function PositionDetailsScreen({ id, role }: { id: string; role: Role }) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const cardId = useId();
  const postingId = useId();
  const [state, setState] = useState<DetailsState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [confirming, setConfirming] = useState<StatusChange>();
  const [done, setDone] = useState<string>();
  const headingRef = useRef<HTMLHeadingElement>(null);
  // After a status change the button that opened the dialog may be gone: focus goes to the heading
  // once the reloaded position is shown (as User details, spec 0005, L-4).
  const focusHeading = useRef(false);
  // Spec 0014: the engine's suggestions, for HR on a draft only; a Hiring Manager neither asks for nor sees them.
  const suggesting = state.kind === 'loaded' && managesPositions(role) && state.position.status === 'Draft';
  const suggestions = useCriteriaSuggestions(api, state.kind === 'loaded' ? state.position.id : undefined, suggesting);

  useEffect(() => {
    let current = true;
    api
      .request<PositionDetails>(`${POSITIONS_URL}/${encodeURIComponent(id)}`)
      .then((position) => {
        if (current) setState({ kind: 'loaded', position });
      })
      .catch((error: unknown) => {
        if (!current) return;
        if (error instanceof ApiError && error.status === 404) setState({ kind: 'not-found' });
        else if (error instanceof ApiError && error.status === 403) setState({ kind: 'forbidden' });
        else setState({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, id, attempt]);

  useEffect(() => {
    if (state.kind === 'loaded' && focusHeading.current) {
      focusHeading.current = false;
      headingRef.current?.focus();
    }
  }, [state]);

  const reload = () => setAttempt((value) => value + 1);
  const when = (iso: string | null) =>
    iso ? new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso)) : t('positionDetails.notYet');

  return (
    <section aria-labelledby="position-details-heading" className="page position-details-page">
      <p className="back-link">
        <Link to="/positions">{t('positionDetails.back')}</Link>
      </p>
      <div className="position-heading-line">
        <h2 id="position-details-heading" tabIndex={-1} ref={headingRef} className="position-heading">
          {state.kind === 'loaded' ? (
            <>
              {state.position.title} — <BusinessId value={state.position.businessId} />
            </>
          ) : (
            t('positionDetails.heading')
          )}
        </h2>
        {/* Spec 0011: the pipeline, for HR and the position's Hiring Manager, once the position has opened. */}
        {state.kind === 'loaded' && state.position.status !== 'Draft' && (
          <Link to={`/positions/${encodeURIComponent(state.position.id)}/pipeline`} className="button-primary position-pipeline-link">
            {t('pipeline.open')}
          </Link>
        )}
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('positionDetails.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('positionDetails.error')}</p>}
        {state.kind === 'not-found' && <p className="state-card state-card-tinted">{t('positionDetails.notFound')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('positionDetails.noPermission')}</p>}
        {done && <p className="form-message form-message-info">{done}</p>}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            reload();
          }}
        >
          {t('positionDetails.retry')}
        </button>
      )}
      {state.kind === 'loaded' && (
        <>
          <section className="card details-card" aria-labelledby={cardId}>
            <h3 id={cardId} className="card-title details-card-title">
              {t('positionDetails.card')}
            </h3>
            <dl className="details-list position-details-list">
              <div>
                <dt>{t('positionDetails.businessId')}</dt>
                <dd>
                  <BusinessId value={state.position.businessId} />
                </dd>
              </div>
              <div>
                <dt>{t('positionDetails.unit')}</dt>
                <dd>{state.position.unit}</dd>
              </div>
              <div>
                <dt>{t('positionDetails.hiringManager')}</dt>
                <dd className={state.position.hiringManager ? undefined : 'cell-muted'}>{state.position.hiringManager?.fullName ?? t('positionDetails.none')}</dd>
              </div>
              <div>
                <dt>{t('positionDetails.status')}</dt>
                <dd>
                  <PositionStatusBadge status={state.position.status} />
                </dd>
              </div>
              <div>
                <dt>{t('positionDetails.created')}</dt>
                <dd>{when(state.position.createdAt)}</dd>
              </div>
              <div>
                <dt>{t('positionDetails.opened')}</dt>
                <dd className={state.position.openedAt ? undefined : 'cell-muted'}>{when(state.position.openedAt)}</dd>
              </div>
              <div>
                <dt>{t('positionDetails.closed')}</dt>
                <dd className={state.position.closedAt ? undefined : 'cell-muted'}>{when(state.position.closedAt)}</dd>
              </div>
            </dl>
            {managesPositions(role) && (
              // The actions area (a column, spec 0005) holds one left-aligned row of actions, as on User details (L-2).
              <div className="details-actions">
                <div role="group" aria-label={t('positionDetails.actions')} className="inline-controls">
                  {state.position.status === 'Draft' && (
                    <Link to={`/positions/${state.position.id}/edit`} className="button-secondary">
                      {t('positionDetails.edit')}
                    </Link>
                  )}
                  {state.position.status === 'Draft' && (
                    <button type="button" className="button-primary button-inline" onClick={() => setConfirming('open')}>
                      {t('positionDetails.open')}
                    </button>
                  )}
                  {state.position.status !== 'Closed' && (
                    <button type="button" className="button-danger" onClick={() => setConfirming('close')}>
                      {t('positionDetails.close')}
                    </button>
                  )}
                  {state.position.status === 'Closed' && (
                    <button type="button" className="button-primary button-inline" onClick={() => setConfirming('reopen')}>
                      {t('positionDetails.reopen')}
                    </button>
                  )}
                </div>
              </div>
            )}
          </section>
          <section className="card posting-card" aria-labelledby={postingId}>
            <h3 id={postingId} className="card-title">
              {t('positionDetails.postingText')}
            </h3>
            {state.position.postingText.trim() === '' ? (
              <p className="posting-empty">{t('positionDetails.postingTextEmpty')}</p>
            ) : (
              // Plain text in a text node: markup shows as written, never interpreted (BR-12b); its language is unknown (BR-12c).
              <p className="posting-text" data-testid="posting-text">
                {state.position.postingText}
              </p>
            )}
          </section>
          {/* Spec 0009: the criteria sit below the posting text. A criteria change answers the details, so the
              status dialogs above hold the new version without a reload. */}
          <CriteriaCard
            position={state.position}
            role={role}
            onChanged={(position) => setState({ kind: 'loaded', position })}
            onReload={() => {
              setDone(undefined);
              suggestions.reload();
              reload();
            }}
            suggest={suggesting ? { running: suggestions.asking, pending: pendingOf(suggestions.load), onSuggest: () => void suggestions.ask() } : undefined}
          />
          {/* Spec 0014: the engine's suggestions, directly below the Criteria card. */}
          {suggesting && (
            <SuggestionsCard
              position={state.position}
              suggestions={suggestions}
              onAccepted={(position) => setState({ kind: 'loaded', position })}
              onReload={() => {
                setDone(undefined);
                reload();
              }}
            />
          )}
          {/* Spec 0010: the position's applications, masked, below the criteria. */}
          <ApplicationsCard position={state.position} />
        </>
      )}
      {confirming && state.kind === 'loaded' && (
        <PositionStatusDialog
          position={state.position}
          change={confirming}
          onClose={() => setConfirming(undefined)}
          onDone={(change) => {
            setDone(t(`positionDetails.done.${change}`, { businessId: state.position.businessId }));
            focusHeading.current = true;
            setConfirming(undefined);
            reload();
          }}
          onReload={() => {
            setDone(undefined);
            setConfirming(undefined);
            reload();
          }}
        />
      )}
    </section>
  );
}
