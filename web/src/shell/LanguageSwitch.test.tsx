import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { LANGUAGE_STORAGE_KEY } from '../i18n/i18n';
import { LANGUAGES_URL, MY_LANGUAGE_URL, textsUrl } from '../i18n/LanguagesProvider';
import { ada, languagesReturn, meReturns, sessionContinues, usersReturn } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

const englishShell = ['ANEW HR', 'Every decision has evidence.', 'System status', 'All systems running', 'Version 0.1.0', 'Database reachable'];
const turkishShell = ['ANEW HR', 'Her kararın kanıtı var.', 'Sistem durumu', 'Tüm sistemler çalışıyor', 'Sürüm 0.1.0', 'Veritabanına erişiliyor'];

describe('LanguageSwitch (spec 0001, AC-4)', () => {
  it('shows every shell text in English by default', async () => {
    renderApp();
    await screen.findByText('All systems running');
    for (const text of englishShell) {
      expect(screen.getByText(text)).toBeInTheDocument();
    }
    expect(screen.getByRole('group', { name: 'Language' })).toBeInTheDocument();
    expect(document.documentElement.lang).toBe('en');
  });

  it('switches every shell text to Turkish', async () => {
    renderApp();
    await screen.findByText('All systems running');

    await userEvent.click(screen.getByRole('button', { name: 'Türkçe' }));

    for (const text of turkishShell) {
      expect(await screen.findByText(text)).toBeInTheDocument();
    }
    expect(screen.getByRole('group', { name: 'Dil' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Türkçe' })).toHaveAttribute('aria-pressed', 'true');
    expect(document.documentElement.lang).toBe('tr');
  });

  it('keeps Turkish after a reload', async () => {
    const first = renderApp();
    await screen.findByText('All systems running');
    await userEvent.click(screen.getByRole('button', { name: 'Türkçe' }));
    await screen.findByText('Tüm sistemler çalışıyor');
    first.unmount();

    expect(window.localStorage.getItem(LANGUAGE_STORAGE_KEY)).toBe('tr');
    renderApp(); // a reload builds a new i18n instance from storage, as main.tsx does

    expect(await screen.findByText('Tüm sistemler çalışıyor')).toBeInTheDocument();
    expect(screen.getByText('Her kararın kanıtı var.')).toBeInTheDocument();
  });

  it('falls back to English for an unknown stored language', async () => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'xx');
    renderApp();
    expect(await screen.findByText('All systems running')).toBeInTheDocument();
  });
});

describe('the organization\'s languages in every switch (spec 0006, AC-7, AC-8, AC-9)', () => {
  const withDeutsch = [
    { tag: 'en', name: 'English', isDefault: true, isBuiltIn: true },
    { tag: 'tr', name: 'Türkçe', isDefault: false, isBuiltIn: true },
    { tag: 'de', name: 'Deutsch', isDefault: false, isBuiltIn: false },
  ];
  const deutschTexts = () => http.get(textsUrl('de'), () => HttpResponse.json({ 'shell.tagline': 'Jede Entscheidung hat Belege.', 'status.healthy': 'Alles läuft' }));

  it('becomes a labelled list of each language in its own name, from the keyboard, on the auth card', async () => {
    server.use(languagesReturn(withDeutsch), deutschTexts());
    renderApp();
    const user = userEvent.setup();

    const list = await screen.findByRole('combobox', { name: 'Language' });
    expect(screen.queryByRole('group', { name: 'Language' })).not.toBeInTheDocument();
    expect(within(list).getAllByRole('option').map((option) => [option.textContent, option.getAttribute('lang')])).toEqual([
      ['English', 'en'],
      ['Türkçe', 'tr'],
      ['Deutsch', 'de'],
    ]);
    expect(list).toHaveValue('en'); // the selected item is the one the closed list shows: text, not colour

    await user.tab();
    expect(list).toHaveFocus(); // first in the card, where the buttons of spec 0001 are
    await user.selectOptions(list, 'Deutsch');

    expect(await screen.findByText('Alles läuft')).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Language' })).toHaveValue('de');
    expect(window.localStorage.getItem(LANGUAGE_STORAGE_KEY)).toBe('de');
    expect(document.documentElement.lang).toBe('de');
  });

  it('is a list in the top bar too, and a signed-in choice is kept for the account', async () => {
    let saved: unknown;
    server.use(
      languagesReturn(withDeutsch),
      deutschTexts(),
      sessionContinues(),
      meReturns({ ...ada, language: 'en' }),
      http.put(MY_LANGUAGE_URL, async ({ request }) => {
        saved = await request.json();
        return new HttpResponse(null, { status: 204 });
      }),
    );
    renderApp();
    await screen.findByRole('link', { name: 'Dashboard' }); // signed in: the frame, not the auth card
    const topBar = screen.getByRole('banner');
    const list = await within(topBar).findByRole('combobox', { name: 'Language' });

    await userEvent.selectOptions(list, 'Deutsch');

    await waitFor(() => expect(saved).toEqual({ tag: 'de' }));
    expect(within(topBar).getByRole('combobox', { name: 'Language' })).toHaveValue('de');
  });

  it('shows a signed-in person their own language from any browser', async () => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'tr'); // this browser's last choice
    server.use(languagesReturn(withDeutsch), deutschTexts(), sessionContinues(), meReturns({ ...ada, language: 'de', languageChosen: true }));
    renderApp();

    await screen.findByRole('link', { name: 'Dashboard' });
    await waitFor(() => expect(within(screen.getByRole('banner')).getByRole('combobox', { name: 'Language' })).toHaveValue('de'));
    expect(document.documentElement.lang).toBe('de');
  });

  it('keeps a signed-in person\'s own language when the screen changes while its texts load (VERIFY round 1, F-1)', async () => {
    let release!: () => void;
    const texts = new Promise<void>((resolve) => (release = resolve));
    server.use(
      languagesReturn(withDeutsch),
      http.get(textsUrl('de'), async () => {
        await texts;
        return HttpResponse.json({ 'shell.tagline': 'Jede Entscheidung hat Belege.', 'status.healthy': 'Alles läuft' });
      }),
      sessionContinues(),
      meReturns({ ...ada, language: 'de' }),
      usersReturn([]),
    );
    renderApp();
    await screen.findByRole('link', { name: 'Dashboard' });

    await userEvent.click(screen.getByRole('link', { name: 'Users' })); // while Deutsch's texts are still on their way
    release();

    const topBar = screen.getByRole('banner');
    await waitFor(() => expect(within(topBar).getByRole('combobox', { name: 'Language' })).toHaveValue('de'));
    expect(document.documentElement.lang).toBe('de');
  });

  it('at the first sign-in an account without a choice keeps the language picked on Sign in and saves it (VERIFY round 1, F-7)', async () => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'de'); // picked on the Sign in card
    let saved: unknown;
    server.use(
      languagesReturn(withDeutsch),
      deutschTexts(),
      sessionContinues(),
      meReturns({ ...ada, language: 'en', languageChosen: false }),
      http.put(MY_LANGUAGE_URL, async ({ request }) => {
        saved = await request.json();
        return new HttpResponse(null, { status: 204 });
      }),
    );
    renderApp();

    await screen.findByRole('link', { name: 'Dashboard' });
    await waitFor(() => expect(within(screen.getByRole('banner')).getByRole('combobox', { name: 'Language' })).toHaveValue('de'));
    await waitFor(() => expect(saved).toEqual({ tag: 'de' }));
  });

  it.each([
    ['fr', 'not offered'],
    ['en', 'the default'],
  ])('an account without a choice gets the default and nothing is saved when the stored language (%s) is %s', async (stored) => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, stored);
    let saved = false;
    server.use(
      languagesReturn(withDeutsch),
      sessionContinues(),
      meReturns({ ...ada, language: 'en', languageChosen: false }),
      http.put(MY_LANGUAGE_URL, () => ((saved = true), new HttpResponse(null, { status: 204 }))),
    );
    renderApp();

    await screen.findByRole('link', { name: 'Dashboard' });
    await waitFor(() => expect(document.documentElement.lang).toBe('en'));
    expect(within(screen.getByRole('banner')).getByRole('combobox', { name: 'Language' })).toHaveValue('en');
    expect(saved).toBe(false);
  });

  it('before sign-in uses the stored choice when the organization offers it', async () => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'de');
    server.use(languagesReturn(withDeutsch), deutschTexts());
    renderApp();

    expect(await screen.findByText('Jede Entscheidung hat Belege.')).toBeInTheDocument();
  });

  it('before sign-in uses the organization\'s default when the stored language is not offered', async () => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'de');
    server.use(
      languagesReturn([
        { tag: 'en', name: 'English', isDefault: false, isBuiltIn: true },
        { tag: 'tr', name: 'Türkçe', isDefault: true, isBuiltIn: true },
      ]),
    );
    renderApp();

    expect(await screen.findByText('Her kararın kanıtı var.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Türkçe' })).toHaveAttribute('aria-pressed', 'true');
  });

  it('before sign-in with no stored choice uses the organization\'s default (VERIFY round 1, F-2)', async () => {
    server.use(
      languagesReturn([
        { tag: 'en', name: 'English', isDefault: false, isBuiltIn: true },
        { tag: 'tr', name: 'Türkçe', isDefault: false, isBuiltIn: true },
        { tag: 'de', name: 'Deutsch', isDefault: true, isBuiltIn: false },
      ]),
      deutschTexts(),
    );
    renderApp();

    expect(await screen.findByText('Jede Entscheidung hat Belege.')).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Language' })).toHaveValue('de');
    expect(document.documentElement.lang).toBe('de');
  });

  it('drops a removed language from the switch and shows the default from the next screen on', async () => {
    let offered = withDeutsch;
    server.use(
      http.get(LANGUAGES_URL, () => HttpResponse.json({ languages: offered })),
      deutschTexts(),
      sessionContinues(),
      meReturns({ ...ada, language: 'de' }),
      usersReturn([]),
    );
    renderApp();
    await screen.findByRole('link', { name: 'Dashboard' }); // signed in: the frame, not the auth card
    const topBar = screen.getByRole('banner');
    await waitFor(() => expect(within(topBar).getByRole('combobox', { name: 'Language' })).toHaveValue('de'));

    offered = withDeutsch.slice(0, 2); // an Administrator removes Deutsch
    await userEvent.click(screen.getByRole('link', { name: 'Users' }));

    expect(await within(topBar).findByRole('group', { name: 'Language' })).toBeInTheDocument();
    expect(within(topBar).queryByRole('button', { name: 'Deutsch' })).not.toBeInTheDocument();
    expect(within(topBar).getByRole('button', { name: 'English' })).toHaveAttribute('aria-pressed', 'true');
    expect(document.documentElement.lang).toBe('en');
  });
});
