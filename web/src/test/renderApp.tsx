import { render } from '@testing-library/react';
import type { Resource } from 'i18next';
import { I18nextProvider } from 'react-i18next';
import { App } from '../App';
import { createI18n } from '../i18n/i18n';

/** Renders the app as main.tsx does; every missing translation key is collected so tests can fail on it. */
export function renderApp(resources?: Resource) {
  const missingKeys: string[] = [];
  const i18n = createI18n({ resources, onMissingKey: (language, key) => missingKeys.push(`${language}:${key}`) });
  const view = render(
    <I18nextProvider i18n={i18n}>
      <App />
    </I18nextProvider>,
  );
  return { ...view, i18n, missingKeys };
}
