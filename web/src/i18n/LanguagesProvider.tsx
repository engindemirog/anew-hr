import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { useAuth, type CurrentUser } from '../auth/useAuth';
import { isBuiltIn, nest, setFallback, storedChoice } from './i18n';
import { BUILT_IN_LANGUAGES, LanguagesContext, type LanguageInfo, type Languages } from './useLanguages';

export const LANGUAGES_URL = '/api/v1/languages';
export const MY_LANGUAGE_URL = '/api/v1/auth/me/language';
export const textsUrl = (tag: string) => `${LANGUAGES_URL}/${encodeURIComponent(tag)}/texts`;

/**
 * The organization's languages for every switch, Setup and Sign in included (spec 0006, AC-2, AC-9).
 * The list is read again on each screen, so a removed language leaves every switch and its people see
 * the default from their next screen on (AC-8); an added language's texts are fetched the same way, so
 * a saved translation shows on the next screen (AC-3). The browser revalidates them by their ETag.
 *
 * Which language is shown: a signed-in person's own (from `me`, AC-7); before sign-in the browser's
 * stored choice if the organization offers it, otherwise the organization's default. An account with no
 * choice of its own adopts, at sign-in, the browser's stored choice if offered, and saves it (A-19). Missing texts fall
 * back to the default, then English (BR-12d).
 */
export function LanguagesProvider({ children }: { children: ReactNode }) {
  const { state, api } = useAuth();
  const { i18n } = useTranslation();
  const { pathname } = useLocation();
  const [languages, setLanguages] = useState<LanguageInfo[]>(BUILT_IN_LANGUAGES);
  const [generation, setGeneration] = useState(0);
  const user = state.kind === 'signed-in' ? state.user : null;
  /**
   * Whose language was applied last: a person once per sign-in; `null` for the browser's stored choice.
   * Set only once the language is shown: a screen change that cancels a run while texts load must not
   * leave the person's language unapplied (VERIFY round 1, F-1).
   */
  const applied = useRef<CurrentUser | null | undefined>(undefined);

  const loadTexts = useCallback(
    async (tag: string) => {
      if (isBuiltIn(tag)) return;
      const texts = await api.request<Record<string, string>>(textsUrl(tag));
      // Replaced whole: a cleared translation must not linger in the old bundle.
      i18n.removeResourceBundle(tag, 'translation');
      i18n.addResourceBundle(tag, 'translation', nest(texts), true, true);
    },
    [api, i18n],
  );

  useEffect(() => {
    let cancelled = false;
    void (async () => {
      let list: LanguageInfo[];
      try {
        list = (await api.request<{ languages: LanguageInfo[] }>(LANGUAGES_URL)).languages;
      } catch {
        return; // unreachable: the switch keeps what it has
      }
      if (cancelled || list.length === 0) return;
      setLanguages(list);
      const defaultTag = list.find((language) => language.isDefault)?.tag ?? 'en';
      setFallback(i18n, defaultTag);

      const offered = (tag: string | null): tag is string => tag !== null && list.some((language) => language.tag === tag);
      let target = i18n.language;
      let adopt: string | null = null;
      if (user && applied.current !== user) {
        const stored = storedChoice();
        // No choice of their own yet: keep what this browser was showing, e.g. picked on Sign in (F-7). The
        // default is not saved as a choice: the browser stores whatever it showed, and a saved default
        // would no longer follow the organization's default.
        adopt = user.languageChosen === false && offered(stored) && stored !== defaultTag ? stored : null;
        target = adopt ?? user.language ?? target;
      } else if (!user && applied.current === undefined) {
        target = storedChoice() ?? defaultTag; // no choice in this browser: the organization's default (F-2)
      }
      if (!offered(target)) target = defaultTag;

      try {
        await Promise.all([...new Set([target, defaultTag])].map(loadTexts));
      } catch {
        // Texts unreachable: the chain still shows the default or English, never a raw key.
      }
      if (cancelled) return;
      await i18n.changeLanguage(target); // also re-renders with texts just loaded
      applied.current = user;
      if (adopt) {
        try {
          await api.request(MY_LANGUAGE_URL, { method: 'PUT', body: { tag: adopt } });
        } catch {
          // Not kept for the account this time; offered again at the next sign-in.
        }
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [api, i18n, user, pathname, generation, loadTexts]);

  const select = useCallback(
    async (tag: string) => {
      try {
        await loadTexts(tag);
      } catch {
        // Shown through the fallback chain until the texts arrive.
      }
      await i18n.changeLanguage(tag);
      if (user) {
        try {
          await api.request(MY_LANGUAGE_URL, { method: 'PUT', body: { tag } });
        } catch {
          // Not kept for the account this time; the choice still holds in this browser.
        }
      }
    },
    [api, i18n, loadTexts, user],
  );

  const refresh = useCallback(() => setGeneration((value) => value + 1), []);
  const value = useMemo<Languages>(() => ({ languages, select, refresh }), [languages, select, refresh]);
  return <LanguagesContext.Provider value={value}>{children}</LanguagesContext.Provider>;
}
