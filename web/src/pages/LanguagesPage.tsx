import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { useLanguages } from '../i18n/useLanguages';
import { AddLanguageDialog } from './AddLanguageDialog';
import { LANGUAGE_OVERVIEW_URL, makeDefaultUrl, type LanguageOverview, type LanguageOverviewItem } from './languageApi';
import { RemoveLanguageDialog } from './RemoveLanguageDialog';

type PageState = { kind: 'loading' } | { kind: 'loaded'; overview: LanguageOverview } | { kind: 'error' } | { kind: 'forbidden' };
type Message = { kind: 'done' | 'error'; text: string; at: number };

/**
 * Spec 0006, Requirements 1–5: the organization's languages as a table card like Users. Add, Translate
 * (added languages), Make default (any), Remove (neither English nor the default).
 */
export function LanguagesPage({ organizationName }: { organizationName: string }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const switches = useLanguages();
  const [state, setState] = useState<PageState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [adding, setAdding] = useState(false);
  const [removing, setRemoving] = useState<LanguageOverviewItem>();
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<Message>();
  const shown = useRef(false);
  const alertRef = useRef<HTMLParagraphElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const [focusHeading, setFocusHeading] = useState(0);

  useEffect(() => {
    let current = true;
    api
      .request<LanguageOverview>(LANGUAGE_OVERVIEW_URL)
      .then((overview) => {
        if (!current) return;
        shown.current = true;
        setState({ kind: 'loaded', overview });
      })
      .catch((error: unknown) => {
        // A refresh after a change keeps the list on screen if it fails; the first load shows the state.
        if (!current || shown.current) return;
        setState(error instanceof ApiError && error.status === 403 ? { kind: 'forbidden' } : { kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, attempt]);

  useEffect(() => {
    if (message?.kind === 'error') alertRef.current?.focus();
  }, [message]);

  // After the dialog has returned focus to its opener: that Remove button leaves with its row.
  useEffect(() => {
    if (focusHeading > 0) headingRef.current?.focus();
  }, [focusHeading]);

  /** The list and every switch read the languages again; the outcome is announced. */
  function changed(text: string) {
    setAttempt((value) => value + 1);
    switches?.refresh();
    setMessage((previous) => ({ kind: 'done', text, at: (previous?.at ?? 0) + 1 }));
  }

  async function makeDefault(language: LanguageOverviewItem) {
    setBusy(true);
    try {
      await api.request(makeDefaultUrl(language.tag), { method: 'POST' });
      changed(t('languages.madeDefault', { name: language.name }));
    } catch {
      setMessage((previous) => ({ kind: 'error', text: t('languages.actionError'), at: (previous?.at ?? 0) + 1 }));
    } finally {
      setBusy(false);
    }
  }

  const defaultName = state.kind === 'loaded' ? (state.overview.languages.find((l) => l.isDefault)?.name ?? '') : '';

  return (
    <section aria-labelledby="languages-heading" className="page languages-page">
      <div className="page-heading-row">
        <h2 id="languages-heading" tabIndex={-1} ref={headingRef}>
          {t('languages.heading')}
        </h2>
        {state.kind === 'loaded' && (
          <button type="button" className="button-primary" onClick={() => setAdding(true)}>
            {t('languages.add')}
          </button>
        )}
      </div>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('languages.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('languages.error')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('languages.noPermission')}</p>}
        {message?.kind === 'done' && (
          <p className="form-message form-message-info" key={message.at}>
            {message.text}
          </p>
        )}
      </div>
      {message?.kind === 'error' && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={message.at}>
          {message.text}
        </p>
      )}
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            setAttempt((value) => value + 1);
          }}
        >
          {t('languages.retry')}
        </button>
      )}
      {state.kind === 'loaded' && (
        <div className="card table-card">
          <div className="table-scroll" role="region" aria-label={t('languages.caption', { organization: organizationName })} tabIndex={0}>
            <table className="users-table languages-table" aria-busy={busy || undefined}>
              <caption>{t('languages.caption', { organization: organizationName })}</caption>
              <thead>
                <tr>
                  <th scope="col">{t('languages.name')}</th>
                  <th scope="col">{t('languages.tag')}</th>
                  <th scope="col">{t('languages.translated')}</th>
                  <th scope="col">
                    <span className="visually-hidden">{t('languages.actions')}</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {state.overview.languages.map((language) => (
                  <tr key={language.tag}>
                    <th scope="row">
                      <span lang={language.tag}>{language.name}</span>
                      {language.isDefault && <span className="language-badge language-badge-default">{t('languages.default')}</span>}
                    </th>
                    <td>
                      <code>{language.tag}</code>
                    </td>
                    <td>
                      {language.translated === null
                        ? t('languages.builtIn')
                        : t('languages.progress', { translated: language.translated, total: state.overview.total })}
                    </td>
                    <td>
                      <div className="row-actions">
                        {!language.isBuiltIn && (
                          <Link to={`/languages/${encodeURIComponent(language.tag)}`} aria-label={t('languages.translateLabel', { name: language.name })}>
                            {t('languages.translate')}
                          </Link>
                        )}
                        {!language.isDefault && (
                          <button
                            type="button"
                            className="button-secondary"
                            disabled={busy}
                            aria-label={t('languages.makeDefaultLabel', { name: language.name })}
                            onClick={() => void makeDefault(language)}
                          >
                            {t('languages.makeDefault')}
                          </button>
                        )}
                        {language.canBeRemoved && (
                          <button
                            type="button"
                            className="button-danger"
                            disabled={busy}
                            aria-label={t('languages.removeLabel', { name: language.name })}
                            onClick={() => setRemoving(language)}
                          >
                            {t('languages.remove')}
                          </button>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
      {adding && (
        <AddLanguageDialog
          onClose={() => setAdding(false)}
          onAdded={(name) => {
            setAdding(false);
            changed(t('languages.added', { name }));
          }}
        />
      )}
      {removing && (
        <RemoveLanguageDialog
          language={removing}
          defaultName={defaultName}
          onClose={() => setRemoving(undefined)}
          onRemoved={() => {
            setRemoving(undefined);
            // The row and its Remove button go: focus goes to the heading, not to the page's end.
            setFocusHeading((value) => value + 1);
            changed(t('languages.removed', { name: removing.name }));
          }}
        />
      )}
    </section>
  );
}
