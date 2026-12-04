import { useTranslation } from 'react-i18next';
import { useSystemStatus, type SystemStatusState } from './useSystemStatus';

/** Badge colour per state (spec 0003, AC-3): green healthy, amber degraded, red error. */
function badge(state: SystemStatusState): string {
  return state.kind === 'loaded' ? state.value.status.toLowerCase() : state.kind;
}

/** The system status of spec 0001: a card on the Dashboard, a strip on Setup and Sign in. */
export function StatusPanel({ variant = 'card' }: { variant?: 'card' | 'strip' }) {
  const { t } = useTranslation();
  const { state, retry } = useSystemStatus();

  return (
    <section aria-labelledby="system-status-heading" className={`status-panel ${variant === 'card' ? 'card' : 'status-strip'}`}>
      <h2 id="system-status-heading" className={variant === 'card' ? 'card-title' : 'status-strip-title'}>
        {t('status.heading')}
      </h2>
      <div role="status" aria-live="polite" data-state={badge(state)}>
        {state.kind === 'loading' && <p className="status-badge status-badge-loading">{t('status.loading')}</p>}
        {state.kind === 'error' && <p className="status-badge status-badge-error">{t('status.error')}</p>}
        {state.kind === 'loaded' && (
          <>
            <p className={`status-badge status-badge-${badge(state)}`}>
              {state.value.status === 'Healthy' ? t('status.healthy') : t('status.degraded')}
            </p>
            <p className="status-detail">{t('status.version', { version: state.value.version })}</p>
            <p className="status-detail">
              {state.value.database === 'Reachable' ? t('status.database.reachable') : t('status.database.unreachable')}
            </p>
          </>
        )}
      </div>
      {state.kind === 'error' && (
        <button type="button" onClick={retry}>
          {t('status.retry')}
        </button>
      )}
    </section>
  );
}
