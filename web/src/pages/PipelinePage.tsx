import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate, useParams } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth, type Role } from '../auth/useAuth';
import { LockIcon } from '../shell/icons';
import type { ApplicationStage } from './candidateApi';
import { StageBadge } from './candidateBadges';
import { ExportCsvDialog } from './ExportCsvDialog';
import { ImportCsvDialog } from './ImportCsvDialog';
import { MoveSeveralDialog } from './MoveSeveralDialog';
import { ArchiveReasonBadge } from './pipelineBadges';
import { pipelineUrl, STAGES, type PipelineCard, type PositionPipeline } from './pipelineApi';
import { BusinessId, managesPositions, POSITIONS_URL, type PositionListItem } from './positionBadges';

type PipelineState = { kind: 'loading' } | { kind: 'loaded'; pipeline: PositionPipeline } | { kind: 'error' } | { kind: 'not-found' } | { kind: 'forbidden' };

/**
 * Recruiting → a position → Pipeline (spec 0011, Requirement 6), drawn as brief Screen 2: the heading with its
 * sub-line, the position picker, four stage columns with their counts and masked cards, the archived list and the
 * notice strip. Every card opens its Application screen, where decisions are made with a rationale; no drag and
 * drop. The server answers the same masked board to HR and to the position's Hiring Manager. Spec 0020: HR moves
 * several applications of a column one step forward from the column head's Move several. Spec 0021: HR exports the
 * board's applications, masked, as a CSV file from the toolbar's Export CSV. Spec 0022: HR imports applicants of an
 * Open position from a CSV file with the toolbar's Import CSV; the board then reloads and the status line counts them.
 */
export function PipelinePage({ role }: { role: Role }) {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const navigate = useNavigate();
  const { id = '' } = useParams();
  const pickerId = useId();
  // The answer is kept with the position it is for: after the picker switches, the old board is not shown as the new one.
  const [answer, setAnswer] = useState<{ for: string; state: PipelineState }>({ for: id, state: { kind: 'loading' } });
  const [attempt, setAttempt] = useState(0);
  const [positions, setPositions] = useState<PositionListItem[]>([]);
  const [movingFrom, setMovingFrom] = useState<ApplicationStage>();
  const [exporting, setExporting] = useState(false);
  const [importing, setImporting] = useState(false);
  // A bulk move's result is kept with the position it is for, as the answer is: another position never shows it (review round 1, L-2).
  const [result, setResult] = useState<{ for: string; text: string }>();
  const headingRef = useRef<HTMLHeadingElement>(null);
  // After a bulk move focus goes to the heading, once the dialog has given it back to its opener (Known traps).
  const focusHeading = useRef(false);

  useEffect(() => {
    let current = true;
    const setState = (state: PipelineState) => setAnswer({ for: id, state });
    api
      .request<PositionPipeline>(pipelineUrl(id))
      .then((pipeline) => {
        if (current) setState({ kind: 'loaded', pipeline });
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

  // The picker: the positions the person may see (the server's row rule) that are Open or Closed. Without it the
  // board still works; the picker then offers the shown position only.
  useEffect(() => {
    let current = true;
    api
      .request<{ positions: PositionListItem[] }>(POSITIONS_URL)
      .then((body) => {
        if (current) setPositions(body.positions.filter((p) => p.status !== 'Draft'));
      })
      .catch(() => undefined);
    return () => {
      current = false;
    };
  }, [api]);

  useEffect(() => {
    if (!movingFrom && focusHeading.current) {
      focusHeading.current = false;
      headingRef.current?.focus();
    }
  }, [movingFrom, answer]);

  const state: PipelineState = answer.for === id ? answer.state : { kind: 'loading' };
  // Dropped as soon as another position is shown, so coming back does not bring it back either.
  if (result && result.for !== id) setResult(undefined);
  const done = result?.for === id ? result.text : undefined;
  const canMove = managesPositions(role);
  const day = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' }).format(new Date(iso));
  const pipeline = state.kind === 'loaded' ? state.pipeline : undefined;
  const active = pipeline?.applications.filter((a) => !a.archived) ?? [];
  const archived = pipeline?.applications.filter((a) => a.archived) ?? [];
  const draft = pipeline?.positionStatus === 'Draft';
  // Spec 0021: the dialog gives focus back to this button when it closes (spec 0005's dialog returns it to its opener).
  const canExport = canMove && !draft && (pipeline?.applications.length ?? 0) > 0;
  // Spec 0022: HR only, Open positions only, also on an empty board.
  const canImport = canMove && pipeline?.positionStatus === 'Open';
  const choices = pipeline && !positions.some((p) => p.id === pipeline.positionId)
    ? [{ id: pipeline.positionId, businessId: pipeline.positionBusinessId, title: pipeline.positionTitle }, ...positions]
    : positions;

  return (
    <section aria-labelledby="pipeline-heading" className="page pipeline-page">
      <p className="back-link">
        <Link to={`/positions/${encodeURIComponent(id)}`}>{t('pipeline.back')}</Link>
      </p>
      <div className="pipeline-heading-block">
        <h2 id="pipeline-heading" tabIndex={-1} ref={headingRef} className="position-heading">
          {pipeline ? (
            <>
              {pipeline.positionTitle} — <BusinessId value={pipeline.positionBusinessId} />
            </>
          ) : (
            t('pipeline.heading')
          )}
        </h2>
        {pipeline && !draft && (
          <p className="pipeline-subline">
            {t('pipeline.subline', { count: pipeline.applications.length, status: t(`positionStatus.${pipeline.positionStatus}`) })}
          </p>
        )}
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('pipeline.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('pipeline.error')}</p>}
        {state.kind === 'not-found' && <p className="state-card state-card-tinted">{t('pipeline.notFound')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('pipeline.noPermission')}</p>}
        {draft && <p className="state-card state-card-tinted">{t('pipeline.draft')}</p>}
        {pipeline && !draft && pipeline.applications.length === 0 && <p className="state-card">{t('pipeline.empty')}</p>}
        {done && <p className="form-message form-message-info">{done}</p>}
      </div>
      {state.kind === 'error' && (
        <button type="button" className="pipeline-retry" onClick={() => {
            setAnswer({ for: id, state: { kind: 'loading' } });
            setAttempt((value) => value + 1);
          }}>
          {t('pipeline.retry')}
        </button>
      )}
      {pipeline && !draft && (
        <>
          {(choices.length > 0 || pipeline.applications.length >= 2 || canExport || canImport) && (
            <div className="pipeline-toolbar">
              {choices.length > 0 && (
                <label htmlFor={pickerId} className="picker-pill">
                  <span>{t('pipeline.picker')}:</span>
                  <select id={pickerId} value={pipeline.positionId} onChange={(event) => void navigate(`/positions/${encodeURIComponent(event.target.value)}/pipeline`)}>
                    {choices.map((p) => (
                      <option key={p.id} value={p.id}>
                        {t('pipeline.pickerOption', { businessId: p.businessId, title: p.title })}
                      </option>
                    ))}
                  </select>
                </label>
              )}
              {/* Spec 0017: two to four applications side by side; shown to everyone who sees the board (HR and the Hiring Manager). */}
              {pipeline.applications.length >= 2 && (
                <Link to={`/positions/${encodeURIComponent(pipeline.positionId)}/compare`} className="button-secondary pipeline-compare">
                  {t('comparison.open')}
                </Link>
              )}
              {/* Spec 0021: HR only, when the board lists at least one application; after Compare candidates. */}
              {canExport && (
                <button
                  type="button"
                  className="button-secondary pipeline-export"
                  onClick={() => {
                    setResult(undefined);
                    setExporting(true);
                  }}
                >
                  {t('export.open')}
                </button>
              )}
              {/* Spec 0022: after Export CSV; the dialog gives focus back to this button when it closes. */}
              {canImport && (
                <button
                  type="button"
                  className="button-secondary pipeline-import"
                  onClick={() => {
                    setResult(undefined);
                    setImporting(true);
                  }}
                >
                  {t('import.open')}
                </button>
              )}
            </div>
          )}
          {pipeline.applications.length > 0 && (
            <div className="pipeline-columns">
              {STAGES.map((stage) => {
                const cards = active.filter((a) => a.stage === stage);
                return (
                  <section key={stage} className="pipeline-column" aria-label={t('pipeline.column', { stage: t(`applicationStage.${stage}`), count: cards.length })}>
                    {/* The head: title and count, then Move several beside the count (spec 0020, Design reference; VERIFY round 1, F-2). */}
                    <div className="pipeline-column-head">
                      <h3 className="pipeline-column-title">
                        <span>{t(`applicationStage.${stage}`)}</span>
                        <span className="pipeline-column-count">{cards.length}</span>
                      </h3>
                      {canMove && stage !== 'Outcome' && cards.length > 0 && (
                        <button
                          type="button"
                          className="button-secondary pipeline-move-several"
                          aria-label={t('moveSeveral.openLabel', { stage: t(`applicationStage.${stage}`) })}
                          onClick={() => {
                            setResult(undefined);
                            setMovingFrom(stage);
                          }}
                        >
                          {t('moveSeveral.open')}
                        </button>
                      )}
                    </div>
                    {cards.length === 0 ? (
                      <p className="pipeline-none">{t('pipeline.none')}</p>
                    ) : (
                      <ul className="pipeline-cards">
                        {cards.map((card) => (
                          <li key={card.id}>
                            <PipelineCardLink card={card} day={day} />
                          </li>
                        ))}
                      </ul>
                    )}
                  </section>
                );
              })}
            </div>
          )}
          {archived.length > 0 && (
            <details className="card pipeline-archived">
              <summary>{t('pipeline.archived', { count: String(archived.length) })}</summary>
              <ul className="pipeline-archived-list">
                {archived.map((card) => (
                  <li key={card.id}>
                    <Link
                      to={`/applications/${encodeURIComponent(card.id)}`}
                      className="pipeline-archived-row"
                      aria-label={t('pipeline.archivedCardName', { businessId: card.candidateBusinessId, stage: t(`applicationStage.${card.stage}`) })}
                    >
                      <span className="masked-id">#{card.candidateBusinessId}</span>
                      <strong className="masked-profile">{t('applications.maskedProfile')}</strong>
                      <span className="pipeline-archived-badges">
                        <StageBadge stage={card.stage} />
                        {card.archiveReason && <ArchiveReasonBadge reason={card.archiveReason} />}
                      </span>
                      {card.archivedAt && <span className="masked-applied">{t('pipeline.archivedOn', { date: day(card.archivedAt) })}</span>}
                    </Link>
                  </li>
                ))}
              </ul>
            </details>
          )}
          <p className="pipeline-notice">
            <LockIcon />
            <span>{t('pipeline.notice')}</span>
          </p>
        </>
      )}
      {movingFrom && pipeline && (
        <MoveSeveralDialog
          positionId={pipeline.positionId}
          stage={movingFrom}
          cards={active.filter((a) => a.stage === movingFrom)}
          onClose={() => setMovingFrom(undefined)}
          onReload={() => setAttempt((value) => value + 1)}
          onDone={(moved, stage) => {
            setResult({ for: id, text: t('moveSeveral.done', { count: moved, stage: t(`applicationStage.${stage}`) }) });
            focusHeading.current = true;
            setMovingFrom(undefined);
            setAttempt((value) => value + 1);
          }}
        />
      )}
      {exporting && pipeline && (
        <ExportCsvDialog
          positionId={pipeline.positionId}
          onClose={() => setExporting(false)}
          onDone={(rows, leftOut) => {
            const counted = t('export.done', { count: rows });
            setResult({ for: id, text: leftOut > 0 ? `${counted} ${t('export.leftOut', { count: leftOut })}` : counted });
            setExporting(false);
          }}
        />
      )}
      {importing && pipeline && (
        <ImportCsvDialog
          positionId={pipeline.positionId}
          positionBusinessId={pipeline.positionBusinessId}
          onClose={() => setImporting(false)}
          onDone={(created) => {
            setResult({ for: id, text: t('import.done', { count: created }) });
            setImporting(false);
            setAttempt((value) => value + 1);
          }}
        />
      )}
      {(draft || (pipeline && pipeline.applications.length === 0)) && (
        <p className="back-link">
          <Link to={`/positions/${encodeURIComponent(id)}`}>{t('pipeline.back')}</Link>
        </p>
      )}
    </section>
  );
}

/** A masked card (brief Screen 2): the violet monospace id, "[Masked profile]" in bold, the two dates. */
function PipelineCardLink({ card, day }: { card: PipelineCard; day: (iso: string) => string }) {
  const { t } = useTranslation();
  return (
    <Link
      to={`/applications/${encodeURIComponent(card.id)}`}
      className="pipeline-card"
      aria-label={t('pipeline.cardName', { businessId: card.candidateBusinessId, stage: t(`applicationStage.${card.stage}`) })}
    >
      <span className="masked-id">#{card.candidateBusinessId}</span>
      <strong className="masked-profile">{t('applications.maskedProfile')}</strong>
      <span className="pipeline-card-date">{t('pipeline.applied', { date: day(card.appliedAt) })}</span>
      <span className="pipeline-card-date">{t('pipeline.inStageSince', { date: day(card.inStageSince) })}</span>
    </Link>
  );
}
