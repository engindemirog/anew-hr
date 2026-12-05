import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { LANGUAGES_URL } from '../i18n/LanguagesProvider';
import { ada, languageOrganization, meReturns, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function openRemove(language?: string) {
  const organization = languageOrganization();
  organization.add('de', 'Deutsch');
  server.use(sessionContinues(), meReturns(ada), ...organization.handlers);
  const { i18n } = renderApp(undefined, { route: '/languages' });
  if (language) await i18n.changeLanguage(language);
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: language === 'tr' ? 'Deutsch dilini kaldır' : 'Remove Deutsch' });
  await user.click(opener);
  return { user, opener, organization, dialog: await screen.findByRole('dialog') };
}

describe('Remove language (spec 0006, AC-8, AC-11)', () => {
  it.each([
    [
      'en',
      'Remove Deutsch?',
      'Deutsch leaves every language switch. People who chose it see English from their next screen on. Its translations are kept and come back if you add de again.',
      'Remove',
      'Deutsch was removed.',
    ],
    [
      'tr',
      'Deutsch kaldırılsın mı?',
      'Deutsch tüm dil seçicilerden çıkar. Bu dili seçmiş kişiler bir sonraki ekrandan itibaren English görür. Çevirileri saklanır ve de yeniden eklenirse geri gelir.',
      'Kaldır',
      'Deutsch kaldırıldı.',
    ],
  ])('names the language, removes it, announces it and leaves focus on the heading (%s)', async (language, title, body, confirm, announced) => {
    const { user, organization, dialog } = await openRemove(language);
    let removed = false;
    server.use(
      http.delete(`${LANGUAGES_URL}/de`, () => {
        removed = true;
        organization.remove('de');
        return new HttpResponse(null, { status: 204 });
      }),
    );
    expect(dialog).toHaveAccessibleName(title);
    expect(dialog).toHaveTextContent(body);
    const button = within(dialog).getByRole('button', { name: confirm });
    expect(button).toHaveFocus(); // the confirm button takes focus, as in spec 0005

    await user.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(removed).toBe(true);
    expect(await screen.findByText(announced)).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText('Deutsch', { selector: 'span' })).not.toBeInTheDocument());
    await waitFor(() => expect(screen.getByRole('heading', { name: language === 'tr' ? 'Diller' : 'Languages' })).toHaveFocus());
  });

  it.each([
    ['en', 'Removing…', 'The language could not be removed. Please try again.'],
    ['tr', 'Kaldırılıyor…', 'Dil kaldırılamadı. Lütfen tekrar deneyin.'],
  ])('shows removing, then a server error as a focused alert (%s)', async (language, removing, error) => {
    const { user, dialog } = await openRemove(language);
    let release: () => void = () => {};
    server.use(
      http.delete(`${LANGUAGES_URL}/de`, async () => {
        await new Promise<void>((resolve) => (release = resolve));
        return HttpResponse.error();
      }),
    );

    await user.keyboard('{Enter}');
    expect(await within(dialog).findByRole('button', { name: removing })).toHaveAttribute('aria-busy', 'true');
    release();

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(error);
    await waitFor(() => expect(alert).toHaveFocus()); // focus moves in an effect after the alert is drawn (B-52)
  });

  it('cancels from the keyboard, keeping Tab inside and returning focus to Remove', async () => {
    const { user, opener, dialog } = await openRemove();
    const cancel = within(dialog).getByRole('button', { name: 'Cancel' });

    await user.tab();
    expect(cancel).toHaveFocus(); // after the last control, back to the first
    await user.keyboard('{Enter}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(opener).toHaveFocus();
  });
});
