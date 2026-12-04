import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ada, meReturns, problem, sam, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { translationsUrl, translationUrl, type Translations } from './languageApi';

function deutsch(): Translations {
  return {
    tag: 'de',
    name: 'Deutsch',
    translated: 1,
    total: 3,
    entries: [
      { key: 'shell.title', english: 'ANEW HR', text: null },
      { key: 'status.version', english: 'Version {{version}}', text: 'Fassung {{version}}' },
      { key: 'session.signOut', english: 'Sign out', text: null },
    ],
  };
}

async function openTranslate(language?: string, answer: () => Response | Promise<Response> = () => HttpResponse.json(deutsch())) {
  server.use(sessionContinues(), meReturns(ada), http.get(translationsUrl('de'), answer));
  const { i18n } = renderApp(undefined, { route: '/languages/de' });
  if (language) await i18n.changeLanguage(language);
  return userEvent.setup();
}

const progress = () => screen.getByText(/texts translated|metnin/);

describe('Translation screen (spec 0006, AC-3, AC-4, AC-11)', () => {
  it('lists every text with its English original naming a field written in the language', async () => {
    await openTranslate();

    expect(await screen.findByRole('heading', { name: 'Translate Deutsch' })).toBeInTheDocument();
    expect(screen.getByText('1 of 3 texts translated')).toBeInTheDocument();
    const list = screen.getByRole('list', { name: 'Texts of Deutsch' });
    const fields = within(list).getAllByRole('textbox');
    expect(fields).toHaveLength(3);
    const version = within(list).getByRole('textbox', { name: 'Version {{version}}' });
    expect(version).toHaveValue('Fassung {{version}}');
    expect(version).toHaveAttribute('lang', 'de');
    expect(within(list).getByText('ANEW HR')).toHaveAttribute('lang', 'en');
    expect(screen.getByRole('link', { name: 'Back to Languages' })).toHaveAttribute('href', '/languages');
  });

  it('saves a row on its own: the count rises, the row is marked and the save is announced; clearing lowers it', async () => {
    const user = await openTranslate();
    const sent: unknown[] = [];
    server.use(
      http.put(translationUrl('de', 'shell.title'), async ({ request }) => {
        sent.push(await request.json());
        return new HttpResponse(null, { status: 204 });
      }),
    );
    const title = await screen.findByRole('textbox', { name: 'ANEW HR' });

    await user.type(title, 'ANEW Personal');
    const row = title.closest('li')!;
    await user.click(within(row).getByRole('button', { name: 'Save' }));

    expect(await within(row).findByText('Saved')).toBeInTheDocument();
    expect(progress()).toHaveTextContent('2 of 3 texts translated');
    expect(screen.getByText('Translation saved: ANEW HR').closest('[role="status"]')).toBeInTheDocument();
    expect(sent).toEqual([{ text: 'ANEW Personal' }]);

    await user.clear(title);
    await user.click(within(row).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(progress()).toHaveTextContent('1 of 3 texts translated'));
    expect(screen.getByText('Translation cleared: ANEW HR')).toBeInTheDocument();
    expect(sent).toEqual([{ text: 'ANEW Personal' }, { text: '' }]);
  });

  it('keeps focus on Save while the row saves, and a second press sends nothing (VERIFY round 1, F-5)', async () => {
    const user = await openTranslate();
    let release!: () => void;
    const answer = new Promise<void>((resolve) => (release = resolve));
    let sent = 0;
    server.use(
      http.put(translationUrl('de', 'shell.title'), async () => {
        sent += 1;
        await answer;
        return new HttpResponse(null, { status: 204 });
      }),
    );
    const title = await screen.findByRole('textbox', { name: 'ANEW HR' });
    await user.type(title, 'ANEW Personal');
    const row = title.closest('li')!;

    await user.click(within(row).getByRole('button', { name: 'Save' }));
    const button = within(row).getByRole('button');
    await waitFor(() => expect(button).toHaveAttribute('aria-disabled', 'true'));
    expect(button).toHaveFocus();
    await user.click(button);
    release();

    expect(await within(row).findByText('Saved')).toBeInTheDocument();
    expect(within(row).getByRole('button', { name: 'Save' })).toHaveFocus();
    expect(sent).toBe(1);
  });

  it('narrows the list by search and by untranslated only, and says when nothing matches', async () => {
    const user = await openTranslate();
    const list = await screen.findByRole('list', { name: 'Texts of Deutsch' });

    await user.click(screen.getByRole('checkbox', { name: 'Untranslated only' }));
    expect(within(list).getAllByRole('listitem').map((item) => item.querySelector('p')?.textContent)).toEqual(['ANEW HR', 'Sign out']);

    await user.type(screen.getByRole('searchbox', { name: 'Search texts' }), 'sign');
    expect(within(screen.getByRole('list', { name: 'Texts of Deutsch' })).getAllByRole('listitem').map((item) => item.querySelector('p')?.textContent)).toEqual(['Sign out']);

    await user.clear(screen.getByRole('searchbox', { name: 'Search texts' }));
    await user.type(screen.getByRole('searchbox', { name: 'Search texts' }), 'fassung');
    expect(screen.queryByRole('list', { name: 'Texts of Deutsch' })).not.toBeInTheDocument();
    expect(screen.getByText('No text matches the search or filter.')).toBeInTheDocument();

    await user.click(screen.getByRole('checkbox', { name: 'Untranslated only' }));
    expect(within(screen.getByRole('list', { name: 'Texts of Deutsch' })).getAllByRole('listitem')).toHaveLength(1); // the translation itself matches
  });

  it.each([
    ['Fassung', 'Keep exactly the placeholders of the English text: the names in double curly braces.'],
    ['x'.repeat(1001), 'This is too long: at most 1000 characters.'],
    ['Fassung $t(shell.title) {{version}}', 'Use only plain text. A placeholder is just a name in double curly braces, with nothing else inside.'],
    ['Fassung {{version, number}}', 'Use only plain text. A placeholder is just a name in double curly braces, with nothing else inside.'],
  ])('refuses a row before sending: %#', async (text, message) => {
    const user = await openTranslate();
    let called = false;
    server.use(http.put(translationUrl('de', 'status.version'), () => ((called = true), new HttpResponse(null, { status: 204 }))));
    const field = await screen.findByRole('textbox', { name: 'Version {{version}}' });

    await user.clear(field);
    await user.click(field);
    await user.paste(text);
    await user.click(within(field.closest('li')!).getByRole('button', { name: 'Save' }));

    const alert = await within(field.closest('li')!).findByRole('alert');
    expect(alert).toHaveTextContent(message);
    expect(field).toHaveAttribute('aria-invalid', 'true');
    expect(field).toHaveAccessibleDescription(message);
    expect(field).toHaveFocus();
    expect(called).toBe(false);
  });

  it.each([
    [problem(400, 'validation', { text: ['validation.placeholders'] }), 'Keep exactly the placeholders of the English text: the names in double curly braces.'],
    [problem(400, 'validation', { text: ['validation.translation-syntax'] }), 'Use only plain text. A placeholder is just a name in double curly braces, with nothing else inside.'],
    [HttpResponse.error(), 'This translation could not be saved. Please try again.'],
  ])('shows the server refusing a row at that row: %#', async (answer, message) => {
    const user = await openTranslate();
    server.use(http.put(translationUrl('de', 'shell.title'), () => answer));
    const field = await screen.findByRole('textbox', { name: 'ANEW HR' });

    await user.type(field, 'ANEW Personal');
    await user.click(within(field.closest('li')!).getByRole('button', { name: 'Save' }));

    expect(await within(field.closest('li')!).findByRole('alert')).toHaveTextContent(message);
    expect(progress()).toHaveTextContent('1 of 3 texts translated');
  });

  it('shows the row while it saves', async () => {
    const user = await openTranslate();
    server.use(
      http.put(translationUrl('de', 'shell.title'), async () => {
        await delay('infinite');
        return new HttpResponse(null, { status: 204 });
      }),
    );
    const field = await screen.findByRole('textbox', { name: 'ANEW HR' });
    await user.type(field, 'x');
    await user.click(within(field.closest('li')!).getByRole('button', { name: 'Save' }));

    expect(within(field.closest('li')!).getByRole('button', { name: 'Saving…' })).toHaveAttribute('aria-busy', 'true');
  });

  it('works in Turkish', async () => {
    const user = await openTranslate('tr');

    expect(await screen.findByRole('heading', { name: 'Deutsch çevirisi' })).toBeInTheDocument();
    expect(screen.getByText('3 metnin 1 tanesi çevrildi')).toBeInTheDocument();
    expect(screen.getByRole('searchbox', { name: 'Metinlerde ara' })).toBeInTheDocument();
    await user.click(screen.getByRole('checkbox', { name: 'Yalnızca çevrilmemişler' }));
    await user.type(screen.getByRole('searchbox', { name: 'Metinlerde ara' }), 'zzz');
    expect(screen.getByText('Aramaya veya filtreye uyan metin yok.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Dillere dön' })).toBeInTheDocument();
  });

  it.each([
    ['en', 'Loading texts…'],
    ['tr', 'Metinler yükleniyor…'],
  ])('shows the loading state (%s)', async (language, text) => {
    await openTranslate(language, async () => {
      await delay('infinite');
      return HttpResponse.json({});
    });
    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it.each([
    ['en', 'The texts could not be loaded.', 'Try again'],
    ['tr', 'Metinler yüklenemedi.', 'Tekrar dene'],
  ])('shows the error state with a retry (%s)', async (language, text, retry) => {
    let fail = true;
    const user = await openTranslate(language, () => (fail ? HttpResponse.error() : HttpResponse.json(deutsch())));

    expect(await screen.findByText(text)).toBeInTheDocument();
    fail = false;
    await user.click(screen.getByRole('button', { name: retry }));
    expect(await screen.findByRole('list', { name: /Deutsch/ })).toBeInTheDocument();
  });

  it.each([
    ['en', 'This language is not offered.'],
    ['tr', 'Bu dil sunulmuyor.'],
  ])('says a removed or unknown language is not offered (%s)', async (language, text) => {
    await openTranslate(language, () => problem(404, 'not-found'));
    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it('shows the no-permission state to any other role', async () => {
    server.use(sessionContinues(), meReturns(sam), http.get(translationsUrl('de'), () => problem(403, 'auth.forbidden')));
    renderApp(undefined, { route: '/languages/de' });
    expect(await screen.findByText('You do not have permission to manage languages.')).toBeInTheDocument();
  });
});
