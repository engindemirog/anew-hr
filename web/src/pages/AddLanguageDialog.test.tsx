import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { LANGUAGES_URL } from '../i18n/LanguagesProvider';
import { ada, languageOrganization, meReturns, problem, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function openAddLanguage(language?: string) {
  const organization = languageOrganization();
  server.use(sessionContinues(), meReturns(ada), ...organization.handlers);
  const { i18n } = renderApp(undefined, { route: '/languages' });
  if (language) await i18n.changeLanguage(language);
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: language === 'tr' ? 'Dil ekle' : 'Add language' });
  await user.click(opener);
  return { user, opener, organization, dialog: await screen.findByRole('dialog') };
}

describe('Add language (spec 0006, AC-2, AC-11)', () => {
  it('adds a language: it is announced, listed with 0 translated, and offered in the switch', async () => {
    const { user, opener, organization, dialog } = await openAddLanguage();
    let sent: unknown;
    server.use(
      http.post(LANGUAGES_URL, async ({ request }) => {
        sent = await request.json();
        organization.add('de', 'Deutsch');
        return HttpResponse.json({ tag: 'de' });
      }),
    );
    expect(dialog).toHaveAccessibleName('Add language');
    const tag = within(dialog).getByRole('textbox', { name: 'Language tag' });
    expect(tag).toHaveFocus();
    expect(tag).toHaveAccessibleDescription('For example de, fr or pt-BR.');

    await user.type(tag, 'de');
    await user.type(within(dialog).getByRole('textbox', { name: 'Name in the language itself' }), 'Deutsch');
    await user.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(sent).toEqual({ tag: 'de', name: 'Deutsch' });
    await waitFor(() => expect(opener).toHaveFocus()); // the dialog returns focus in its effect cleanup (B-54)
    expect(await screen.findByText('Deutsch was added.')).toBeInTheDocument();
    expect(await screen.findByText('0 of 3')).toBeInTheDocument();
    expect(await within(screen.getByRole('banner')).findByRole('combobox', { name: 'Language' })).toBeInTheDocument();
    expect(within(screen.getByRole('banner')).getByRole('option', { name: 'Deutsch' })).toHaveAttribute('lang', 'de');
  });

  it.each([
    ['en', { tag: ['validation.language-tag'] }, 'Language tag', 'Enter a language tag such as de or pt-BR.'],
    ['en', { tag: ['validation.language-rtl'] }, 'Language tag', 'Right-to-left languages are not supported yet.'],
    ['en', { name: ['validation.required'] }, 'Name in the language itself', 'This field is required.'],
    ['en', { name: ['validation.too-long'] }, 'Name in the language itself', 'This is too long: at most 50 characters.'],
    ['tr', { tag: ['validation.language-tag'] }, 'Dil etiketi', 'de veya pt-BR gibi bir dil etiketi girin.'],
    ['tr', { tag: ['validation.language-rtl'] }, 'Dil etiketi', 'Sağdan sola yazılan diller henüz desteklenmiyor.'],
    ['tr', { name: ['validation.too-long'] }, 'Dilin kendi dilindeki adı', 'Bu çok uzun: en fazla 50 karakter.'],
  ])('refuses at its field (%s, %o)', async (language, errors, label, message) => {
    const { user, dialog } = await openAddLanguage(language);
    server.use(http.post(LANGUAGES_URL, () => problem(400, 'validation', errors)));

    await user.click(within(dialog).getByRole('button', { name: language === 'tr' ? 'Dil ekle' : 'Add language' }));

    const field = await within(dialog).findByRole('textbox', { name: label });
    await waitFor(() => expect(field).toHaveFocus());
    expect(field).toHaveAttribute('aria-invalid', 'true');
    expect(field).toHaveAccessibleDescription(expect.stringContaining(message));
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it.each([
    ['en', 'Language tag', 'This language is already offered.'],
    ['tr', 'Dil etiketi', 'Bu dil zaten sunuluyor.'],
  ])('refuses a tag already offered at the tag (%s)', async (language, label, message) => {
    const { user, dialog } = await openAddLanguage(language);
    server.use(http.post(LANGUAGES_URL, () => problem(409, 'languages.tag-taken')));

    await user.type(within(dialog).getByRole('textbox', { name: label }), 'EN');
    await user.keyboard('{Enter}');

    const field = within(dialog).getByRole('textbox', { name: label });
    await waitFor(() => expect(field).toHaveAccessibleDescription(expect.stringContaining(message)));
  });

  it.each([
    ['en', 'Adding…', 'The language could not be added. Please try again.'],
    ['tr', 'Ekleniyor…', 'Dil eklenemedi. Lütfen tekrar deneyin.'],
  ])('shows saving, then a server error as a focused alert, without closing (%s)', async (language, saving, error) => {
    const { user, dialog } = await openAddLanguage(language);
    let release: () => void = () => {};
    server.use(
      http.post(LANGUAGES_URL, async () => {
        await new Promise<void>((resolve) => (release = resolve));
        return HttpResponse.error();
      }),
    );

    await user.keyboard('{Enter}');
    const busy = await within(dialog).findByRole('button', { name: saving });
    expect(busy).toHaveAttribute('aria-busy', 'true');
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument(); // busy: Escape does not close
    release();

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(error);
    await waitFor(() => expect(alert).toHaveFocus()); // focus moves in an effect after the alert is drawn (B-54)
  });

  it('keeps Tab inside, and Escape closes and returns focus', async () => {
    const { user, opener, dialog } = await openAddLanguage();
    const cancel = within(dialog).getByRole('button', { name: 'Cancel' });
    const add = within(dialog).getByRole('button', { name: 'Add language' });

    add.focus();
    await user.tab();
    expect(within(dialog).getByRole('textbox', { name: 'Language tag' })).toHaveFocus();
    await user.tab({ shift: true });
    expect(add).toHaveFocus();
    cancel.focus();
    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(opener).toHaveFocus();
  });
});
