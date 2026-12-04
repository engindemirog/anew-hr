import i18next, { type i18n, type Resource } from 'i18next';
import { initReactI18next } from 'react-i18next';
import en from './locales/en.json';
import tr from './locales/tr.json';

/** Built-in UI languages of the shell. Tenant-managed languages arrive with the Localization module (BR-12b). */
export const SUPPORTED_LANGUAGES = ['en', 'tr'] as const;
export type Language = (typeof SUPPORTED_LANGUAGES)[number];
export const DEFAULT_LANGUAGE: Language = 'en';
export const LANGUAGE_STORAGE_KEY = 'anewhr.language';

export const bundledResources: Resource = {
  en: { translation: en },
  tr: { translation: tr },
};

function isLanguage(value: string | null): value is Language {
  return value !== null && (SUPPORTED_LANGUAGES as readonly string[]).includes(value);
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

function writeStored(storage: Storage | undefined, language: Language): void {
  try {
    storage?.setItem(LANGUAGE_STORAGE_KEY, language);
  } catch {
    // Storage full or blocked: the choice holds for this page only.
  }
}

export function storedLanguage(storage: Storage | undefined = browserStorage()): Language {
  const value = readStored(storage);
  return isLanguage(value) ? value : DEFAULT_LANGUAGE;
}

export interface CreateI18nOptions {
  resources?: Resource;
  storage?: Storage | undefined;
  /** Called when a key is missing in the chosen language and in English. Tests fail on it. */
  onMissingKey?: (language: string, key: string) => void;
}

/**
 * BR-12b: a text missing in the chosen language falls back to English; a raw resource key is
 * never rendered (a key missing everywhere renders as empty text and is reported).
 */
export function createI18n({ resources = bundledResources, storage = browserStorage(), onMissingKey }: CreateI18nOptions = {}): i18n {
  const instance = i18next.createInstance();
  void instance.use(initReactI18next).init({
    resources,
    lng: storedLanguage(storage),
    fallbackLng: DEFAULT_LANGUAGE,
    supportedLngs: [...SUPPORTED_LANGUAGES],
    interpolation: { escapeValue: false },
    initAsync: false,
    saveMissing: true,
    missingKeyHandler: (languages, _namespace, key) => onMissingKey?.(languages.join(','), key),
    parseMissingKeyHandler: () => '',
  });
  const applyLanguage = (language: string) => {
    if (isLanguage(language)) {
      writeStored(storage, language);
    }
    if (typeof document !== 'undefined') {
      document.documentElement.lang = language;
    }
  };
  applyLanguage(instance.language);
  instance.on('languageChanged', applyLanguage);
  return instance;
}
