import { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useLocation, useParams, useSearchParams } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { LockIcon } from '../shell/icons';
import { useMediaQuery, WIDE } from '../shell/useMediaQuery';
import { CandidateChooser } from './CandidateChooser';
import { ComparisonCards } from './ComparisonCards';
import { ComparisonGrid } from './ComparisonGrid';
import { comparisonApi, FEWEST, inColumnOrder, MOST, type ComparisonView } from './comparisonApi';
import { pipelineUrl, type PositionPipeline } from './pipelineApi';
import { BusinessId } from './positionBadges';

type PipelineLoad = { kind: 'loading' } | { kind: 'loaded'; pipeline: PositionPipeline } | { kind: 'error' } | { kind: 'not-found' } | { kind: 'forbidden' };
type ComparisonLoad = { kind: 'loaded'; view: ComparisonView } | { kind: 'error' };

/** The address keeps the choice (`?applications=…`); a choice the screen cannot show is cleared with this mark in the history state. */
const ADDRESS_REFUSED = { addressRefused: true };
const PARAM = 'applications';

/** Recruiting → a position → Pipeline → **Compare candidates** (spec 0017), keyed by the position so a switch starts afresh. */
export function ComparisonPage() {
  const { id = '' } = useParams();
  return <Comparison key={id} positionId={id} />;
}

/**
 * The Comparison screen (spec 0017): Screen 2's frame — back link, heading with the position's business id, the violet
 * notice strip "not ranked" — then **Choose candidates** and, with two to four chosen, the grid (from 768 px) or one card
 * per criterion (below). The choice lives in the address, so reload and Back show the same comparison. Nothing here ranks,
 * sorts, filters or decides: the only links lead to the Application screens and the Pipeline.
 */
function Comparison({ positionId }: { positionId: string }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const location = useLocation();
  const wide = useMediaQuery(WIDE);
  const [searchParams, setSearchParams] = useSearchParams();
  const [pipelineLoad, setPipelineLoad] = useState<PipelineLoad>({ kind: 'loading' });
  const [pipelineAttempt, setPipelineAttempt] = useState(0);
  const [answer, setAnswer] = useState<{ for: string; load: ComparisonLoad }>();
  const [compareAttempt, setCompareAttempt] = useState(0);
  const [refused, setRefused] = useState<{ at: number }>();

  useEffect(() => {
    let current = true;
    api
      .request<PositionPipeline>(pipelineUrl(positionId))
      .then((pipeline) => {
        if (current) setPipelineLoad({ kind: 'loaded', pipeline });
      })
      .catch((error: unknown) => {
        if (!current) return;
        if (error instanceof ApiError && error.status === 404) setPipelineLoad({ kind: 'not-found' });
        else if (error instanceof ApiError && error.status === 403) setPipelineLoad({ kind: 'forbidden' });
        else setPipelineLoad({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, positionId, pipelineAttempt]);

  const pipeline = pipelineLoad.kind === 'loaded' ? pipelineLoad.pipeline : undefined;
  const cards = useMemo(() => (pipeline ? inColumnOrder(pipeline.applications) : []), [pipeline]);
  const named = searchParams.getAll(PARAM);
  const addressValid = named.length <= MOST && new Set(named).size === named.length && named.every((chosenId) => cards.some((card) => card.id === chosenId));
  const chosen = pipeline && addressValid ? named : [];
  const key = chosen.length >= FEWEST ? chosen.join(',') : '';
  const addressRefused = (location.state as typeof ADDRESS_REFUSED | null)?.addressRefused === true;

  // An address naming an unknown application, one of another position, one twice or more than four: cleared, with its message.
  useEffect(() => {
    if (pipeline && !addressValid) setSearchParams({}, { replace: true, state: ADDRESS_REFUSED });
  }, [pipeline, addressValid, setSearchParams]);

  useEffect(() => {
    if (!key) return undefined;
    let current = true;
    comparisonApi
      .get(api, positionId, key.split(','))
      .then((view) => {
        if (current) setAnswer({ for: key, load: { kind: 'loaded', view } });
      })
      .catch((error: unknown) => {
        if (!current) return;
        // The server refused the choice or did not find one of it (another position's, or gone meanwhile): pick again.
        if (error instanceof ApiError && (error.status === 400 || error.status === 404)) setSearchParams({}, { replace: true, state: ADDRESS_REFUSED });
        else setAnswer({ for: key, load: { kind: 'error' } });
      });
    return () => {
      current = false;
    };
  }, [api, positionId, key, compareAttempt, setSearchParams]);

  function toggle(applicationId: string, checked: boolean) {
    if (checked && chosen.length >= MOST) {
      setRefused((previous) => ({ at: (previous?.at ?? 0) + 1 }));
      return;
    }

    setRefused(undefined);
    const next = checked ? [...chosen, applicationId] : chosen.filter((value) => value !== applicationId);
    const ordered = cards.filter((card) => next.includes(card.id)).map((card) => card.id);
    setSearchParams(new URLSearchParams(ordered.map((value) => [PARAM, value])), { replace: true });
  }

  const comparison = key && answer?.for === key ? answer.load : undefined;
  const view = comparison?.kind === 'loaded' ? comparison.view : undefined;

  return (
    <section aria-labelledby="comparison-heading" className="page comparison-page">
      <p className="back-link">
        <Link to={`/positions/${encodeURIComponent(positionId)}/pipeline`}>{t('comparison.back')}</Link>
      </p>
      <h2 id="comparison-heading" className="position-heading">
        {pipeline ? (
          <>
            {t('comparison.heading')} — {pipeline.positionTitle} — <BusinessId value={pipeline.positionBusinessId} />
          </>
        ) : (
          t('comparison.heading')
        )}
      </h2>
      <p className="comparison-notice">
        <LockIcon />
        <span>{t('comparison.notice')}</span>
      </p>
      <div role="status" aria-live="polite" className="page-status" data-state={pipelineLoad.kind}>
        {pipelineLoad.kind === 'loading' && <p className="state-card">{t('comparison.loading')}</p>}
        {pipelineLoad.kind === 'error' && <p className="state-card state-card-error">{t('comparison.error')}</p>}
        {pipelineLoad.kind === 'not-found' && <p className="state-card state-card-tinted">{t('comparison.notFound')}</p>}
        {pipelineLoad.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('comparison.noPermission')}</p>}
        {pipeline && cards.length < FEWEST && <p className="state-card">{t('comparison.tooFew')}</p>}
        {pipeline && addressRefused && chosen.length === 0 && <p className="state-card state-card-tinted">{t('comparison.address')}</p>}
      </div>
      {pipelineLoad.kind === 'error' && (
        <button type="button" className="button-secondary comparison-retry" onClick={() => setPipelineAttempt((value) => value + 1)}>
          {t('comparison.retry')}
        </button>
      )}
      {pipeline && cards.length >= FEWEST && (
        <>
          <CandidateChooser cards={cards} chosen={chosen} onToggle={toggle} refused={refused} />
          <div role="status" aria-live="polite" className="page-status comparison-status">
            {chosen.length < FEWEST && <p className="state-card">{t('comparison.pickMore')}</p>}
            {key && !comparison && <p className="state-card">{t('comparison.comparing')}</p>}
            {comparison?.kind === 'error' && <p className="state-card state-card-error">{t('comparison.compareError')}</p>}
            {view && view.criteria.length === 0 && <p className="state-card state-card-tinted">{t('comparison.noCriteria')}</p>}
          </div>
          {comparison?.kind === 'error' && (
            <button type="button" className="button-secondary comparison-retry" onClick={() => {
              setAnswer(undefined);
              setCompareAttempt((value) => value + 1);
            }}>
              {t('comparison.retry')}
            </button>
          )}
          {view && view.criteria.length > 0 && (wide ? <ComparisonGrid view={view} /> : <ComparisonCards view={view} />)}
        </>
      )}
    </section>
  );
}
