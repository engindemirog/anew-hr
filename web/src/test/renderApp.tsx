import { render } from '@testing-library/react';
import type { i18n as I18n, Resource } from 'i18next';
import { I18nextProvider } from 'react-i18next';
import { createMemoryRouter, MemoryRouter, RouterProvider } from 'react-router';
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

/**
 * Renders the app over a memory router the test can move, as the browser's back and forward buttons do: the route
 * stays the same element while its parameters change (spec 0014, review round 1, L-3).
 */
export function renderAppWithRouter(route: string) {
  const missingKeys: string[] = [];
  const i18n = createI18n({ onMissingKey: (language, key) => missingKeys.push(`${language}:${key}`) });
  const router = createMemoryRouter(
    [
      {
        path: '*',
        element: (
          <AuthProvider>
            <App />
          </AuthProvider>
        ),
      },
    ],
    { initialEntries: [route] },
  );
  return {
    ...render(
      <I18nextProvider i18n={i18n}>
        <RouterProvider router={router} />
      </I18nextProvider>,
    ),
    router,
    missingKeys,
  };
}
