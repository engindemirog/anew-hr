import { render } from '@testing-library/react';
import type { i18n as I18n, Resource } from 'i18next';
import { I18nextProvider } from 'react-i18next';
import { MemoryRouter } from 'react-router';
import { App } from '../App';
import { AuthProvider } from '../auth/AuthProvider';
import { createI18n } from '../i18n/i18n';

/**
 * Renders the app as main.tsx does (router, auth, i18n); every missing translation key is
 * collected so tests can fail on it.
 */
export function renderApp(resources?: Resource, { route = '/' }: { route?: string } = {}) {
  const missingKeys: string[] = [];
  const i18n = createI18n({ resources, onMissingKey: (language, key) => missingKeys.push(`${language}:${key}`) });
  return { ...renderWithI18n(i18n, route), i18n, missingKeys };
}

/** Renders the app with a given i18n instance (e.g. one built over a blocked storage). */
export function renderWithI18n(i18n: I18n, route = '/') {
  return render(
    <I18nextProvider i18n={i18n}>
      <MemoryRouter initialEntries={[route]}>
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>
    </I18nextProvider>,
  );
}
