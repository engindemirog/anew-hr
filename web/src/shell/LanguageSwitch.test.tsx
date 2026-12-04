import { cleanup, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { beforeEach, describe, expect, it } from 'vitest';
import { LANGUAGE_STORAGE_KEY } from '../i18n/i18n';
import en from '../i18n/locales/en.json';
import tr from '../i18n/locales/tr.json';
import { LANGUAGES_URL, MY_LANGUAGE_URL, textsUrl } from '../i18n/LanguagesProvider';
import type { LanguageInfo } from '../i18n/useLanguages';
import { ada, languagesReturn, meReturns, sam, sessionContinues, signInSucceeds, usersReturn } from '../test/handlers';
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
    let asked = 0;
    server.use(
      languagesReturn(withDeutsch),
      http.get(textsUrl('de'), async () => {
        asked += 1;
        await texts;
        return HttpResponse.json({ 'shell.tagline': 'Jede Entscheidung hat Belege.', 'status.healthy': 'Alles läuft' });
      }),
      sessionContinues(),
      meReturns({ ...ada, language: 'de' }),
      usersReturn([]),
    );
    renderApp();
    await screen.findByRole('link', { name: 'Dashboard' });
    await waitFor(() => expect(asked).toBe(1)); // the signed-in run is waiting for Deutsch's texts (review round 3, I-1)

    await userEvent.click(screen.getByRole('link', { name: 'Users' })); // while those texts are still on their way
    release();

    const topBar = screen.getByRole('banner');
    await waitFor(() => expect(within(topBar).getByRole('combobox', { name: 'Language' })).toHaveValue('de'));
    expect(document.documentElement.lang).toBe('de');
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

describe('adopting a language picked on Sign in (spec 0006, AC-7; plan A-19, review round 3)', () => {
  const offeredWithDefault = (defaultTag: string) =>
    ['en', 'tr', 'de'].map((tag) => ({ tag, name: { en: 'English', tr: 'Türkçe', de: 'Deutsch' }[tag]!, isDefault: tag === defaultTag, isBuiltIn: tag !== 'de' }));
  const deutschTexts = () => http.get(textsUrl('de'), () => HttpResponse.json({ 'shell.tagline': 'Jede Entscheidung hat Belege.', 'status.healthy': 'Alles läuft' }));
  const settled = () => http.get('*/__settled', () => new HttpResponse(null, { status: 204 }));

  /** How many times a signed-in run asked for the languages: the provider's run after sign-in starts with that. */
  let signedInListings = 0;
  beforeEach(() => {
    signedInListings = 0;
  });
  const languagesOf = (offered: () => LanguageInfo[]) =>
    http.get(LANGUAGES_URL, ({ request }) => {
      if (request.headers.get('Authorization')) signedInListings += 1;
      return HttpResponse.json({ languages: offered() });
    });

  /** Every PUT of the account's language, recorded as it reaches the server. */
  function savedLanguages(status = 204) {
    const puts: unknown[] = [];
    const handler = http.put(MY_LANGUAGE_URL, async ({ request }) => {
      const at = puts.push('arriving') - 1;
      puts[at] = await request.json();
      return new HttpResponse(null, { status });
    });
    return { puts, handler };
  }

  /**
   * The signed-in run has shown `lang`; one more round trip after it, so a PUT that run sent has reached
   * the server before a test says none was sent (review round 3, M-2).
   */
  async function signedInRunShows(lang: string) {
    await screen.findAllByText(new RegExp(sam.fullName)); // signed in: the frame, in any language
    await waitFor(() => expect(signedInListings).toBeGreaterThan(0)); // the signed-in run has its list
    await waitFor(() => expect(document.documentElement.lang).toBe(lang));
    // Round trips after the last signed-in run's list, until no further run starts one: a PUT that run
    // sends goes out before any later request does.
    let runs: number;
    do {
      runs = signedInListings;
      await fetch(new URL('/__settled', window.location.href));
      await fetch(new URL('/__settled', window.location.href));
    } while (runs !== signedInListings);
  }

  /** Picks a language with the Sign in card's switch, then signs in; `card` holds the card's texts as they show after the pick. */
  async function pickThenSignIn(language: string, card: { email: string; password: string; submit: string } = en.signIn) {
    const user = userEvent.setup();
    await user.selectOptions(await screen.findByRole('combobox'), language);
    await waitFor(() => expect(screen.getByRole('combobox')).toHaveDisplayValue(language));
    await user.type(screen.getByLabelText(card.email), 'sam@acme.test');
    await user.type(screen.getByLabelText(card.password), 'correct horse battery');
    await user.click(screen.getByRole('button', { name: card.submit }));
  }

  it('saves a language picked on Sign in for an account without a choice', async () => {
    const { puts, handler } = savedLanguages();
    server.use(languagesOf(() => offeredWithDefault('en')), deutschTexts(), signInSucceeds(), meReturns({ ...sam, language: 'en', languageChosen: false }), handler, settled());
    renderApp();

    await pickThenSignIn('Deutsch');

    await signedInRunShows('de');
    expect(puts).toEqual([{ tag: 'de' }]);
  });

  it('saves nothing when the default changed after this browser showed the old one', async () => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'tr'); // shown while Türkçe was the default; never picked
    const { puts, handler } = savedLanguages();
    server.use(languagesOf(() => offeredWithDefault('en')), sessionContinues(), meReturns({ ...sam, language: 'en', languageChosen: false }), handler, settled());
    renderApp();

    await signedInRunShows('en');
    expect(puts).toEqual([]);
  });

  it('does not adopt another account\'s stored language', async () => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'de'); // the previous person's, on a shared browser
    const { puts, handler } = savedLanguages();
    server.use(languagesOf(() => offeredWithDefault('tr')), deutschTexts(), sessionContinues(), meReturns({ ...sam, language: 'tr', languageChosen: false }), handler, settled());
    renderApp();

    await signedInRunShows('tr');
    expect(puts).toEqual([]);
  });

  it('saves nothing after a reload once the pick was used at sign-in', async () => {
    const { puts, handler } = savedLanguages(500); // not kept for the account: it still has no choice
    server.use(languagesOf(() => offeredWithDefault('tr')), deutschTexts(), signInSucceeds(), meReturns({ ...sam, language: 'tr', languageChosen: false }), handler, settled());
    renderApp();
    await pickThenSignIn('Deutsch', tr.signIn); // the card shows Türkçe, the default, where Deutsch lacks a text
    await signedInRunShows('de');
    expect(puts).toEqual([{ tag: 'de' }]);

    cleanup(); // the reload: same tab, same session
    server.use(sessionContinues());
    renderApp();

    await signedInRunShows('tr');
    expect(puts).toEqual([{ tag: 'de' }]);
  });

  it('saves nothing when the account already has a choice', async () => {
    const { puts, handler } = savedLanguages();
    server.use(languagesOf(() => offeredWithDefault('en')), deutschTexts(), signInSucceeds(), meReturns({ ...sam, language: 'tr', languageChosen: true }), handler, settled());
    renderApp();

    await pickThenSignIn('Deutsch');

    await signedInRunShows('tr');
    expect(puts).toEqual([]);
  });

  it('saves nothing when the picked language is no longer offered at sign-in', async () => {
    let offered = offeredWithDefault('en');
    const { puts, handler } = savedLanguages();
    server.use(languagesOf(() => offered), deutschTexts(), signInSucceeds(), meReturns({ ...sam, language: 'en', languageChosen: false }), handler, settled());
    renderApp();
    await pickThenSignIn('Deutsch');
    offered = offered.filter((language) => language.tag !== 'de'); // removed while the person signs in

    await signedInRunShows('en');
    expect(puts).toEqual([]);
  });

  it('saves nothing when the picked language is the default', async () => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'en'); // the card starts in English
    const { puts, handler } = savedLanguages();
    server.use(languagesOf(() => offeredWithDefault('tr')), signInSucceeds(), meReturns({ ...sam, language: 'tr', languageChosen: false }), handler, settled());
    renderApp();

    await pickThenSignIn('Türkçe', tr.signIn);

    await signedInRunShows('tr');
    expect(puts).toEqual([]);
  });
});
