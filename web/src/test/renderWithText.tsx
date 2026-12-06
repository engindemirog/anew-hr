import { render } from '@testing-library/react';
import type { ReactNode } from 'react';
import { I18nextProvider } from 'react-i18next';
import { MemoryRouter } from 'react-router';
import { createI18n } from '../i18n/i18n';

/** A component with the product's texts in the given language and a router for its links; missing keys are collected. */
export async function renderWithText(node: ReactNode, language = 'en') {
  const missingKeys: string[] = [];
  const i18n = createI18n({ onMissingKey: (lng, key) => missingKeys.push(`${lng}:${key}`) });
  await i18n.changeLanguage(language);
  const result = render(
    <I18nextProvider i18n={i18n}>
      <MemoryRouter>{node}</MemoryRouter>
    </I18nextProvider>,
  );
  return { ...result, i18n, missingKeys };
}
