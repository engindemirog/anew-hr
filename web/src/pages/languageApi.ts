import { LANGUAGES_URL } from '../i18n/LanguagesProvider';

/** Spec 0006: the Administrator's language endpoints. */
export const LANGUAGE_OVERVIEW_URL = `${LANGUAGES_URL}/overview`;
export const languageUrl = (tag: string) => `${LANGUAGES_URL}/${encodeURIComponent(tag)}`;
export const makeDefaultUrl = (tag: string) => `${languageUrl(tag)}/default`;
export const translationsUrl = (tag: string) => `${languageUrl(tag)}/translations`;
export const translationUrl = (tag: string, key: string) => `${translationsUrl(tag)}/${encodeURIComponent(key)}`;

export interface LanguageOverviewItem {
  tag: string;
  name: string;
  isDefault: boolean;
  isBuiltIn: boolean;
  /** None for a built-in: its texts ship with the product. */
  translated: number | null;
  canBeRemoved: boolean;
}

export interface LanguageOverview {
  total: number;
  languages: LanguageOverviewItem[];
}

export interface TranslationEntry {
  key: string;
  english: string;
  text: string | null;
}

export interface Translations {
  tag: string;
  name: string;
  translated: number;
  total: number;
  entries: TranslationEntry[];
}

const placeholder = /\{\{\s*([^{}\s]+)\s*\}\}/g;

/** Exactly {{name}}: no spaces, no format, no '-', no path, no extra brace around it. */
const strictPlaceholder = /(?<!\{)\{\{[A-Za-z][A-Za-z0-9_]*\}\}(?!\})/g;

/** The client's mirror of the server's check (spec 0006, AC-4): the same placeholder names, as many of each. */
export function placeholdersMatch(english: string, text: string): boolean {
  const names = (value: string) => [...value.matchAll(placeholder)].map((match) => match[1]).sort();
  return names(english).join('\u0000') === names(text).join('\u0000');
}

/** The client's mirror of the server's syntax check (review round 1, M-1): nothing i18next would interpret. */
export function isPlainText(text: string): boolean {
  const rest = text.replace(strictPlaceholder, '');
  return !rest.includes('{{') && !rest.includes('}}') && !rest.includes('$t(');
}
