import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { LockIcon } from '../shell/icons';
import { ChangeModelDialog } from './ChangeModelDialog';
import { TestOutcomeBadge, useModelName } from './engineBadges';
import { EngineProviderForm } from './EngineProviderForm';
import { changedMeanwhile, ENGINE_PROVIDER_URL, ENGINE_TEST_URL, type ConnectionTestResult, type EngineProviderView } from './engineProviderApi';
import { RemoveProviderDialog } from './RemoveProviderDialog';
import { ReplaceKeyDialog } from './ReplaceKeyDialog';

type PageState = { kind: 'loading' } | { kind: 'loaded'; view: EngineProviderView } | { kind: 'error' } | { kind: 'forbidden' };
type Message = { kind: 'done' | 'error' | 'changed'; text: string; at: number };
type Open = 'model' | 'key' | 'remove' | undefined;

/**
 * Spec 0013, AC-1, AC-4, AC-10: the organization's engine provider. Not set up: what it is for, and the form. Set
 * up: the key-value card of brief Screen 1 (provider, model, the key as "•••• 7Qx2", last test, last changed) with
 * Test connection, Change model, Replace key and Remove. The key is never shown, only its last four characters.
 */
export function EngineProviderPage() {
  const { t, i18n } = useTranslation();
  const { api } = useAuth();
  const modelName = useModelName();
  const [state, setState] = useState<PageState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [open, setOpen] = useState<Open>();
  const [testing, setTesting] = useState(false);
  const [message, setMessage] = useState<Message>();
  const [focusCard, setFocusCard] = useState(0);
  const shown = useRef(false);
  // Test connection stays focusable while it runs (a disabled button drops focus to the page body), so a second
  // press is ignored here, before any state has rendered (VERIFY round 1, L-1).
  const testInFlight = useRef(false);
  const alertRef = useRef<HTMLDivElement>(null);
  const cardHeadingRef = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    let current = true;
    api
      .request<EngineProviderView>(ENGINE_PROVIDER_URL)
      .then((view) => {
        if (!current) return;
        shown.current = true;
        setState({ kind: 'loaded', view });
      })
      .catch((error: unknown) => {
        // A refresh after a change keeps the screen if it fails; the first load shows the state.
        if (!current || shown.current) return;
        setState(error instanceof ApiError && error.status === 403 ? { kind: 'forbidden' } : { kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, attempt]);

  useEffect(() => {
    if (message && message.kind !== 'done') alertRef.current?.focus();
  }, [message]);

  // After a save or a removal, once the new card is on screen (and a dialog has returned focus): its heading.
  useEffect(() => {
    if (focusCard > 0) cardHeadingRef.current?.focus();
  }, [focusCard, state]);

  const announce = (kind: Message['kind'], text: string) => setMessage((previous) => ({ kind, text, at: (previous?.at ?? 0) + 1 }));

  function saved(view: EngineProviderView, text: string) {
    setOpen(undefined);
    setState({ kind: 'loaded', view });
    setFocusCard((value) => value + 1);
    announce('done', text);
  }

  function reload() {
    setOpen(undefined);
    setMessage(undefined);
    setAttempt((value) => value + 1);
  }

  const when = (iso: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));

  async function test(version: number) {
    if (testInFlight.current) return;
    testInFlight.current = true;
    setTesting(true);
    setMessage(undefined);
    try {
      const result = await api.request<ConnectionTestResult>(ENGINE_TEST_URL, { method: 'POST', body: { version } });
      const outcome = t(`engineOutcome.${result.outcome}`);
      announce('done', result.kept ? t('engineProvider.tested', { outcome }) : t('engineProvider.testedNotKept', { outcome }));
      setAttempt((value) => value + 1);
    } catch (error) {
      // Changed or removed meanwhile (review L-4): either way the screen is out of date, and Reload shows the set-up.
      if (changedMeanwhile(error)) announce('changed', t('engineProvider.changed'));
      else announce('error', t('engineProvider.testError'));
    } finally {
      testInFlight.current = false;
      setTesting(false);
    }
  }

  const view = state.kind === 'loaded' ? state.view : undefined;
  const setup = view?.setup ?? undefined;
  const models = view?.choices.find((c) => c.provider === setup?.provider)?.models ?? [];

  return (
    <section aria-labelledby="engine-provider-heading" className="page engine-provider-page">
      <div className="page-heading-row">
        <h2 id="engine-provider-heading">{t('engineProvider.heading')}</h2>
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('engineProvider.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('engineProvider.error')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('engineProvider.noPermission')}</p>}
        {testing && <p className="form-message form-message-info">{t('engineProvider.testing')}</p>}
        {message?.kind === 'done' && (
          <p className="form-message form-message-info" key={message.at}>
            {message.text}
          </p>
        )}
      </div>
      {message && message.kind !== 'done' && (
        <div role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={message.at}>
          <p>{message.text}</p>
          {message.kind === 'changed' && (
            <button type="button" className="button-secondary" onClick={reload}>
              {t('engineProvider.reload')}
            </button>
          )}
        </div>
      )}
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            setAttempt((value) => value + 1);
          }}
        >
          {t('engineProvider.retry')}
        </button>
      )}
      {view && !setup && (
        <section className="card details-card engine-card" aria-labelledby="engine-intro-heading">
          <h3 id="engine-intro-heading" className="card-title details-card-title" tabIndex={-1} ref={cardHeadingRef}>
            {t('engineProvider.notSetUp')}
          </h3>
          <p>{t('engineProvider.intro')}</p>
          <EngineProviderForm choices={view.choices} onSaved={(next) => saved(next, t('engineProvider.savedDone'))} onReload={reload} />
          <p className="pipeline-notice engine-notice">
            <LockIcon />
            <span>{t('engineProvider.notice')}</span>
          </p>
        </section>
      )}
      {setup && (
        <section className="card details-card engine-card" aria-labelledby="engine-setup-heading">
          <h3 id="engine-setup-heading" className="card-title details-card-title" tabIndex={-1} ref={cardHeadingRef}>
            {t('engineProvider.setUp')}
          </h3>
          <dl className="engine-info">
            <div className="profile-item">
              <dt>{t('engineProvider.provider')}</dt>
              <dd>{t(`engineProviderName.${setup.provider}`)}</dd>
            </div>
            <div className="profile-item">
              <dt>{t('engineProvider.model')}</dt>
              <dd>{modelName(setup.model)}</dd>
            </div>
            <div className="profile-item">
              <dt>{t('engineProvider.apiKey')}</dt>
              <dd>
                <span className="engine-key" aria-label={t('engineProvider.keyEndingLabel', { lastFour: setup.keyLastFour })}>
                  {t('engineProvider.keyEnding', { lastFour: setup.keyLastFour })}
                </span>
              </dd>
            </div>
            <div className="profile-item">
              <dt>{t('engineProvider.lastTest')}</dt>
              <dd className="candidate-badge-line">
                <TestOutcomeBadge outcome={setup.lastTestOutcome} />
                {setup.lastTestedAt && <span>{when(setup.lastTestedAt)}</span>}
              </dd>
            </div>
            <div className="profile-item">
              <dt>{t('engineProvider.lastChanged')}</dt>
              <dd>{when(setup.updatedAt)}</dd>
            </div>
          </dl>
          <div className="details-actions">
            <div className="inline-controls">
              <button type="button" className="button-primary engine-action" aria-disabled={testing || undefined} aria-busy={testing || undefined} onClick={() => void test(setup.version)}>
                {testing ? t('engineProvider.testing') : t('engineProvider.test')}
              </button>
              <button type="button" className="button-secondary" disabled={testing} onClick={() => setOpen('model')}>
                {t('engineProvider.changeModel')}
              </button>
              <button type="button" className="button-secondary" disabled={testing} onClick={() => setOpen('key')}>
                {t('engineProvider.replaceKey')}
              </button>
              <button type="button" className="button-danger" disabled={testing} onClick={() => setOpen('remove')}>
                {t('engineProvider.remove')}
              </button>
            </div>
          </div>
          <p className="pipeline-notice engine-notice">
            <LockIcon />
            <span>{t('engineProvider.notice')}</span>
          </p>
        </section>
      )}
      {setup && open === 'model' && (
        <ChangeModelDialog setup={setup} models={models} onClose={() => setOpen(undefined)} onSaved={(next) => saved(next, t('engineProvider.modelChanged'))} onReload={reload} />
      )}
      {setup && open === 'key' && (
        <ReplaceKeyDialog setup={setup} onClose={() => setOpen(undefined)} onSaved={(next) => saved(next, t('engineProvider.keyReplaced'))} onReload={reload} />
      )}
      {setup && open === 'remove' && (
        <RemoveProviderDialog
          setup={setup}
          onClose={() => setOpen(undefined)}
          onRemoved={() => {
            setOpen(undefined);
            setFocusCard((value) => value + 1);
            announce('done', t('engineProvider.removed'));
            setAttempt((value) => value + 1);
          }}
          onReload={reload}
        />
      )}
    </section>
  );
}
