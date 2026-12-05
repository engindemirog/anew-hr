import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { LANGUAGES_URL } from '../i18n/LanguagesProvider';
import { ada, languageOrganization, meReturns, problem, sam, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { LANGUAGE_OVERVIEW_URL } from './languageApi';

const rowsOf = (table: HTMLElement) =>
  within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => [within(row).getByRole('rowheader').textContent, ...within(row).getAllByRole('cell').slice(0, 2).map((cell) => cell.textContent)]);

async function openLanguages(language?: string, organization = languageOrganization()) {
  server.use(sessionContinues(), meReturns(ada), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/languages' });
  if (language) await rendered.i18n.changeLanguage(language);
  return { ...rendered, organization };
}

describe('Languages screen (spec 0006, AC-1, AC-6, AC-11)', () => {
  it('lists English as the default and Türkçe, with what each allows', async () => {
    const organization = languageOrganization();
    organization.add('de', 'Deutsch');
    await openLanguages(undefined, organization);

    const table = await screen.findByRole('table', { name: 'Languages of Acme' });
    expect(rowsOf(table)).toEqual([
      ['EnglishDefault', 'en', 'Built in'],
      ['Türkçe', 'tr', 'Built in'],
      ['Deutsch', 'de', '0 of 3'],
    ]);
    expect(within(table).getByText('Deutsch')).toHaveAttribute('lang', 'de');
    // English and the default offer no Remove; built-ins have no Translate.
    expect(within(table).queryByRole('button', { name: 'Remove English' })).not.toBeInTheDocument();
    expect(within(table).queryByRole('button', { name: 'Make English the default' })).not.toBeInTheDocument();
    expect(within(table).queryByRole('link', { name: 'Translate Türkçe' })).not.toBeInTheDocument();
    expect(within(table).getByRole('button', { name: 'Remove Türkçe' })).toBeInTheDocument();
    expect(within(table).getByRole('link', { name: 'Translate Deutsch' })).toHaveAttribute('href', '/languages/de');
    expect(within(table).getByRole('button', { name: 'Make Deutsch the default' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Languages of Acme' })).toHaveAttribute('tabindex', '0');
  });

  it('shows the list in Turkish', async () => {
    await openLanguages('tr');

    const table = await screen.findByRole('table', { name: 'Acme dilleri' });
    expect(rowsOf(table)).toEqual([
      ['EnglishVarsayılan', 'en', 'Yerleşik'],
      ['Türkçe', 'tr', 'Yerleşik'],
    ]);
    expect(screen.getByRole('heading', { name: 'Diller' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Dil ekle' })).toBeInTheDocument();
  });

  it.each([
    ['en', 'Loading languages…'],
    ['tr', 'Diller yükleniyor…'],
  ])('shows the loading state (%s)', async (language, text) => {
    server.use(
      http.get(LANGUAGE_OVERVIEW_URL, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );
    server.use(sessionContinues(), meReturns(ada));
    const { i18n } = renderApp(undefined, { route: '/languages' });
    await i18n.changeLanguage(language);
    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it.each([
    ['en', 'The languages could not be loaded.', 'Try again'],
    ['tr', 'Diller yüklenemedi.', 'Tekrar dene'],
  ])('shows the error state with a retry that loads the list (%s)', async (language, text, retry) => {
    const organization = languageOrganization();
    let fail = true;
    server.use(sessionContinues(), meReturns(ada), organization.handlers[0], http.get(LANGUAGE_OVERVIEW_URL, () => (fail ? HttpResponse.error() : HttpResponse.json({ total: 3, languages: organization.rows() }))));
    const { i18n } = renderApp(undefined, { route: '/languages' });
    await i18n.changeLanguage(language);

    expect(await screen.findByText(text)).toBeInTheDocument();
    fail = false;
    await userEvent.click(screen.getByRole('button', { name: retry }));
    expect(await screen.findByRole('table')).toBeInTheDocument();
  });

  it.each([
    ['en', 'You do not have permission to manage languages.'],
    ['tr', 'Dilleri yönetme yetkiniz yok.'],
  ])('shows the no-permission state to any other role, who has no Languages item (%s)', async (language, text) => {
    server.use(sessionContinues(), meReturns(sam), http.get(LANGUAGE_OVERVIEW_URL, () => problem(403, 'auth.forbidden')));
    const { i18n } = renderApp(undefined, { route: '/languages' });
    await i18n.changeLanguage(language);

    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(within(screen.getByRole('navigation', { name: language === 'tr' ? 'Ana menü' : 'Main' })).queryByRole('link', { name: language === 'tr' ? 'Diller' : 'Languages' })).not.toBeInTheDocument();
  });

  it('makes a language the default from the keyboard, announces it, and updates the list', async () => {
    const organization = languageOrganization();
    organization.add('de', 'Deutsch');
    server.use(http.post(`${LANGUAGES_URL}/de/default`, () => {
      organization.makeDefault('de');
      return new HttpResponse(null, { status: 204 });
    }));
    await openLanguages(undefined, organization);
    const user = userEvent.setup();
    const button = await screen.findByRole('button', { name: 'Make Deutsch the default' });

    button.focus();
    await user.keyboard('{Enter}');

    expect((await screen.findByText('Deutsch is now the default language.')).closest('[role="status"]')).toHaveClass('page-status');
    await waitFor(() => expect(rowsOf(screen.getByRole('table'))[2][0]).toBe('DeutschDefault'));
    expect(screen.queryByRole('button', { name: 'Remove Deutsch' })).not.toBeInTheDocument(); // the default now
    expect(screen.queryByRole('button', { name: 'Remove English' })).not.toBeInTheDocument(); // never
    expect(screen.getByRole('button', { name: 'Make English the default' })).toBeInTheDocument();
  });

  it('announces a refused change as an alert', async () => {
    const organization = languageOrganization();
    server.use(http.post(`${LANGUAGES_URL}/tr/default`, () => problem(404, 'not-found')));
    await openLanguages(undefined, organization);

    await userEvent.click(await screen.findByRole('button', { name: 'Make Türkçe the default' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('The change could not be saved. Please try again.');
    await waitFor(() => expect(alert).toHaveFocus()); // focus moves in an effect after the alert is drawn (as B-52)
  });
});
