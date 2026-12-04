import { useEffect, useId, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { isPlainText, placeholdersMatch, translationsUrl, translationUrl, type TranslationEntry, type Translations } from './languageApi';

const SHOWN_CODES = ['validation.placeholders', 'validation.translation-syntax', 'validation.translation-too-long'];
const MAX_LENGTH = 1000;

type PageState = { kind: 'loading' } | { kind: 'loaded'; translations: Translations } | { kind: 'error' } | { kind: 'not-found' } | { kind: 'forbidden' };
type RowState = { kind: 'idle' } | { kind: 'saving' } | { kind: 'saved' } | { kind: 'refused'; code: string } | { kind: 'failed' };

/**
 * Spec 0006, Requirement 3, AC-3, AC-4: every product text of an added language, its English original
 * and an editable translation, one row each, each saving on its own. Search and "untranslated only"
 * narrow the list; the count follows each save.
 */
export function TranslatePage() {
  const { t } = useTranslation();
  const { api } = useAuth();
  const { tag = '' } = useParams();
  const [state, setState] = useState<PageState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  /** The saved texts, by key: the count and the filter read them. */
  const [saved, setSaved] = useState<Record<string, string | null>>({});
  const [query, setQuery] = useState('');
  const [untranslatedOnly, setUntranslatedOnly] = useState(false);
  /** The keys the filter showed when it last changed: a row saved now stays in view (its field keeps focus). */
  const [untranslatedWhenFiltered, setUntranslatedWhenFiltered] = useState<Set<string>>(new Set());
  const [announcement, setAnnouncement] = useState('');
  const searchId = useId();

  useEffect(() => {
    let current = true;
    api
      .request<Translations>(translationsUrl(tag))
      .then((translations) => {
        if (!current) return;
        setSaved(Object.fromEntries(translations.entries.map((e) => [e.key, e.text])));
        setState({ kind: 'loaded', translations });
      })
      .catch((error: unknown) => {
        if (!current) return;
        const status = error instanceof ApiError ? error.status : 0;
        setState(status === 403 ? { kind: 'forbidden' } : status === 404 ? { kind: 'not-found' } : { kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, tag, attempt]);

  const entries = useMemo(() => (state.kind === 'loaded' ? state.translations.entries : []), [state]);
  const translated = entries.filter((e) => saved[e.key]).length;
  const needle = query.trim().toLocaleLowerCase();
  const visible = entries.filter(
    (e) =>
      (!untranslatedOnly || untranslatedWhenFiltered.has(e.key)) &&
      (needle.length === 0 || e.english.toLocaleLowerCase().includes(needle) || (saved[e.key] ?? '').toLocaleLowerCase().includes(needle)),
  );

  function filterUntranslated(on: boolean) {
    setUntranslatedOnly(on);
    setUntranslatedWhenFiltered(new Set(entries.filter((e) => !saved[e.key]).map((e) => e.key)));
  }

  const name = state.kind === 'loaded' ? state.translations.name : tag;
  return (
    <section aria-labelledby="translate-heading" className="page translate-page">
      <p className="back-link">
        <Link to="/languages">{t('translate.back')}</Link>
      </p>
      <h2 id="translate-heading">{t('translate.heading', { name })}</h2>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('translate.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('translate.error')}</p>}
        {state.kind === 'not-found' && <p className="state-card state-card-tinted">{t('translate.notFound')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('languages.noPermission')}</p>}
        {announcement && <p className="visually-hidden">{announcement}</p>}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            setAttempt((value) => value + 1);
          }}
        >
          {t('translate.retry')}
        </button>
      )}
      {state.kind === 'loaded' && (
        <div className="card translate-card">
          <div className="translate-toolbar">
            <p className="translate-progress">{t('translate.progress', { translated, total: entries.length })}</p>
            <div className="form-field translate-search">
              <label htmlFor={searchId}>{t('translate.search')}</label>
              <input id={searchId} type="search" value={query} onChange={(event) => setQuery(event.target.value)} autoComplete="off" />
            </div>
            <label className="checkbox-field">
              <input type="checkbox" checked={untranslatedOnly} onChange={(event) => filterUntranslated(event.target.checked)} />
              {t('translate.untranslatedOnly')}
            </label>
          </div>
          {visible.length === 0 ? (
            <p className="state-card state-card-tinted translate-empty">{t('translate.nothingMatches')}</p>
          ) : (
            <ul className="translate-list" aria-label={t('translate.listLabel', { name })}>
              {visible.map((entry) => (
                <TranslationRow
                  key={entry.key}
                  tag={tag}
                  entry={entry}
                  savedText={saved[entry.key] ?? null}
                  onSaved={(text) => {
                    setSaved((current) => ({ ...current, [entry.key]: text }));
                    setAnnouncement(t(text ? 'translate.saved' : 'translate.cleared', { text: entry.english }));
                  }}
                />
              ))}
            </ul>
          )}
        </div>
      )}
    </section>
  );
}

interface TranslationRowProps {
  tag: string;
  entry: TranslationEntry;
  savedText: string | null;
  onSaved: (text: string | null) => void;
}

/** One text: its English original names the field, which is written in the language (lang) it translates to. */
function TranslationRow({ tag, entry, savedText, onSaved }: TranslationRowProps) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const id = useId();
  const [value, setValue] = useState(savedText ?? '');
  const [row, setRow] = useState<RowState>({ kind: 'idle' });
  const field = useRef<HTMLTextAreaElement>(null);

  async function save() {
    const text = value.trim();
    if (text.length > MAX_LENGTH) {
      setRow({ kind: 'refused', code: 'validation.translation-too-long' });
      field.current?.focus();
      return;
    }
    if (text.length > 0 && !isPlainText(text)) {
      setRow({ kind: 'refused', code: 'validation.translation-syntax' });
      field.current?.focus();
      return;
    }
    if (text.length > 0 && !placeholdersMatch(entry.english, text)) {
      setRow({ kind: 'refused', code: 'validation.placeholders' });
      field.current?.focus();
      return;
    }
    setRow({ kind: 'saving' });
    try {
      await api.request(translationUrl(tag, entry.key), { method: 'PUT', body: { text } });
      setRow({ kind: 'saved' });
      onSaved(text.length > 0 ? text : null);
    } catch (error) {
      const code = error instanceof ApiError && error.status === 400 ? error.errors.text?.[0] : undefined;
      setRow(code ? { kind: 'refused', code: code === 'validation.too-long' ? 'validation.translation-too-long' : code } : { kind: 'failed' });
      field.current?.focus();
    }
  }

  const changed = value.trim() !== (savedText ?? '');
  const problem = row.kind === 'refused' ? t(SHOWN_CODES.includes(row.code) ? row.code : 'validation.invalid') : row.kind === 'failed' ? t('translate.serverError') : undefined;
  return (
    <li className="translate-row" data-state={row.kind}>
      <p id={`${id}-english`} className="translate-english" lang="en">
        {entry.english}
      </p>
      <textarea
        ref={field}
        id={id}
        lang={tag}
        rows={Math.min(4, Math.max(1, Math.ceil(entry.english.length / 60)))}
        value={value}
        aria-labelledby={`${id}-english`}
        aria-invalid={problem ? true : undefined}
        aria-describedby={problem ? `${id}-error` : undefined}
        onChange={(event) => {
          setValue(event.target.value);
          if (row.kind !== 'saving') setRow({ kind: 'idle' });
        }}
      />
      <div className="translate-row-actions">
        <button
          type="button"
          className="button-secondary"
          // Not `disabled` while saving: a disabled button drops focus to the page (VERIFY round 1, F-5).
          aria-disabled={row.kind === 'saving' || undefined}
          aria-busy={row.kind === 'saving' || undefined}
          aria-describedby={`${id}-english`}
          onClick={() => {
            if (row.kind !== 'saving') void save();
          }}
        >
          {row.kind === 'saving' ? t('translate.saving') : t('translate.save')}
        </button>
        {row.kind === 'saved' && !changed && <span className="translate-saved">{t('translate.savedMark')}</span>}
      </div>
      {problem && (
        <p id={`${id}-error`} role="alert" className="field-error">
          {problem}
        </p>
      )}
    </li>
  );
}
