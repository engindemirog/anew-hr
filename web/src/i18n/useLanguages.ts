import { createContext, useContext } from 'react';

/** A language the organization offers (spec 0006): its tag, its own name, and whether it ships with the product. */
export interface LanguageInfo {
  tag: string;
  name: string;
  isDefault: boolean;
  isBuiltIn: boolean;
}

export interface Languages {
  /** What every switch offers: the organization's languages, or the built-ins until they arrive. */
  languages: LanguageInfo[];
  /** The person chose a language in a switch: shown at once, and kept for their account when signed in (AC-7). */
  select(tag: string): Promise<void>;
  /** The organization's languages changed (the Languages screen): read them again. */
  refresh(): void;
}

export const BUILT_IN_LANGUAGES: LanguageInfo[] = [
  { tag: 'en', name: 'English', isDefault: true, isBuiltIn: true },
  { tag: 'tr', name: 'Türkçe', isDefault: false, isBuiltIn: true },
];

export const LanguagesContext = createContext<Languages | null>(null);

/** The organization's languages, or none outside the provider (a switch then offers the built-ins). */
export function useLanguages(): Languages | null {
  return useContext(LanguagesContext);
}
