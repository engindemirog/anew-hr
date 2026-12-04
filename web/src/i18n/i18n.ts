import i18next, { type i18n, type Resource } from 'i18next';
import { initReactI18next } from 'react-i18next';
import en from './locales/en.json';
import tr from './locales/tr.json';

/**
 * The built-in UI languages: their texts ship with the web app. An organization may add more (spec
 * 0006); their texts come from the server (`LanguagesProvider`).
 */
export const SUPPORTED_LANGUAGES = ['en', 'tr'] as const;
export type Language = (typeof SUPPORTED_LANGUAGES)[number];
export const DEFAULT_LANGUAGE: Language = 'en';
export const LANGUAGE_STORAGE_KEY = 'anewhr.language';

export const bundledResources: Resource = {
  en: { translation: en },
  tr: { translation: tr },
};

export function isBuiltIn(value: string | null | undefined): value is Language {
  return value != null && (SUPPORTED_LANGUAGES as readonly string[]).includes(value);
}

/**
 * The browser storage, or undefined where it is blocked (site data off, sandboxed frame): reading
 * `window.localStorage` itself can throw. The app then runs in the default language, unpersisted.
 */
function browserStorage(): Storage | undefined {
  try {
    return window.localStorage;
  } catch {
    return undefined;
  }
}

function readStored(storage: Storage | undefined): string | null {
  try {
    return storage?.getItem(LANGUAGE_STORAGE_KEY) ?? null;
  } catch {
    return null;
  }
}

function writeStored(storage: Storage | undefined, language: string): void {
  try {
    storage?.setItem(LANGUAGE_STORAGE_KEY, language);
  } catch {
    // Storage full or blocked: the choice holds for this page only.
  }
}

/** The stored choice if it is built in, else English: what the first screen shows before the organization's languages arrive. */
export function storedLanguage(storage: Storage | undefined = browserStorage()): Language {
  const value = readStored(storage);
  return isBuiltIn(value) ? value : DEFAULT_LANGUAGE;
}

/** The browser's stored choice as it was saved, built in or added (spec 0006, AC-7); checked against the organization's languages. */
export function storedChoice(storage: Storage | undefined = browserStorage()): string | null {
  return readStored(storage);
}

export const PICKED_STORAGE_KEY = 'anewhr.language-picked';

function tabStorage(): Storage | undefined {
  try {
    return window.sessionStorage;
  } catch {
    return undefined;
  }
}

/**
 * A language the person picked with the switch while signed out, in this tab (plan 0006, A-19). Only
 * such a pick is offered to an account without a choice at sign-in; a language the browser merely
 * stored (shown as the default, or another person's) never is.
 */
export function markPicked(tag: string): void {
  try {
    tabStorage()?.setItem(PICKED_STORAGE_KEY, tag);
  } catch {
    // Blocked: the pick shows here, but is not offered to the account.
  }
}

export function pickedChoice(): string | null {
  try {
    return tabStorage()?.getItem(PICKED_STORAGE_KEY) ?? null;
  } catch {
    return null;
  }
}

/** Used once: the sign-in that read it consumes it, adopted or not. */
export function clearPicked(): void {
  try {
    tabStorage()?.removeItem(PICKED_STORAGE_KEY);
  } catch {
    // Blocked: nothing was kept.
  }
}

export interface CreateI18nOptions {
  resources?: Resource;
  storage?: Storage | undefined;
  /** Called when a key is missing in the chosen language and in English. Tests fail on it. */
  onMissingKey?: (language: string, key: string) => void;
}

/**
 * BR-12b/d: a text missing in the chosen language falls back to the organization's default, then to
 * English (`setFallback`); a raw resource key is never rendered (a key missing everywhere renders as
 * empty text and is reported). Texts are plain text: React escapes them (spec 0006, AC-4).
 */
export function createI18n({ resources = bundledResources, storage = browserStorage(), onMissingKey }: CreateI18nOptions = {}): i18n {
  const instance = i18next.createInstance();
  void instance.use(initReactI18next).init({
    resources,
    lng: storedLanguage(storage),
    fallbackLng: [DEFAULT_LANGUAGE],
    // escapeValue off: React escapes. Nesting off: i18next 27 has no switch for it, so its markers are a
    // NUL pair no stored text can hold (PostgreSQL refuses NUL in text), and a translation reading
    // `$t(…)` stays literal text (spec 0006, review round 1, M-1).
    interpolation: { escapeValue: false, nestingPrefix: '\u0000', nestingSuffix: '\u0000' },
    initAsync: false,
    saveMissing: true,
    missingKeyHandler: (languages, _namespace, key) => onMissingKey?.(languages.join(','), key),
    parseMissingKeyHandler: () => '',
  });
  const setDocumentLanguage = (language: string) => {
    if (typeof document !== 'undefined') {
      document.documentElement.lang = language;
    }
  };
  setDocumentLanguage(instance.language);
  // Only a change is stored: the first screen's English must not overwrite a stored added language.
  instance.on('languageChanged', (language: string) => {
    writeStored(storage, language);
    setDocumentLanguage(language);
  });
  return instance;
}

/** The fallback chain of the organization: its default, then English (BR-12d, spec 0006, AC-5). */
export function setFallback(instance: i18n, defaultLanguage: string): void {
  const chain = defaultLanguage === DEFAULT_LANGUAGE ? [DEFAULT_LANGUAGE] : [defaultLanguage, DEFAULT_LANGUAGE];
  instance.options.fallbackLng = chain;
}

type Tree = { [key: string]: string | Tree };

/** The server's flat key → text map as the nested resource i18next reads. */
export function nest(texts: Record<string, string>): Tree {
  const root: Tree = {};
  for (const [key, text] of Object.entries(texts)) {
    const parts = key.split('.');
    let node = root;
    for (const part of parts.slice(0, -1)) {
      const next = node[part];
      if (typeof next === 'object') {
        node = next;
      } else {
        const created: Tree = {};
        node[part] = created;
        node = created;
      }
    }
    node[parts[parts.length - 1]] = text;
  }
  return root;
}
