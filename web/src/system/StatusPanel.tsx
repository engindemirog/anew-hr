import { useTranslation } from 'react-i18next';
import { useSystemStatus } from './useSystemStatus';

export function StatusPanel() {
  const { t } = useTranslation();
  const { state, retry } = useSystemStatus();

  return (
    <section aria-labelledby="system-status-heading" className="status-panel">
      <h2 id="system-status-heading">{t('status.heading')}</h2>
      <div role="status" aria-live="polite" data-state={state.kind === 'loaded' ? state.value.status.toLowerCase() : state.kind}>
        {state.kind === 'loading' && <p>{t('status.loading')}</p>}
        {state.kind === 'error' && <p>{t('status.error')}</p>}
        {state.kind === 'loaded' && (
          <>
            <p>{state.value.status === 'Healthy' ? t('status.healthy') : t('status.degraded')}</p>
            <p>{t('status.version', { version: state.value.version })}</p>
            <p>{state.value.database === 'Reachable' ? t('status.database.reachable') : t('status.database.unreachable')}</p>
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
