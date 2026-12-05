import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ada, meReturns, problem, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { SET_PASSWORD_URL } from './userBadges';

const TOKEN = 'abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQ';
const PASSWORD = 'a brand new password';

async function openLink(hash = `#t=${TOKEN}`, language?: string) {
  const { i18n } = renderApp(undefined, { route: `/set-password${hash}` });
  if (language) await i18n.changeLanguage(language);
  await screen.findByRole('heading', { name: language === 'tr' ? 'Parolanızı belirleyin' : 'Set your password' });
  return userEvent.setup();
}

describe('Set your password (spec 0005, AC-3, AC-4, AC-12)', () => {
  it('sets the password with the link from the fragment, then opens Sign in with the account-ready notice', async () => {
    let sent: unknown;
    server.use(
      http.post(SET_PASSWORD_URL, async ({ request }) => {
        sent = await request.json();
        return new HttpResponse(null, { status: 204 });
      }),
    );
    const user = await openLink();

    await user.type(screen.getByLabelText('Password'), PASSWORD);
    await user.type(screen.getByLabelText('Repeat the password'), `${PASSWORD}{Enter}`);

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(screen.getByText('Your account is ready. Sign in with your new password.')).toHaveAttribute('role', 'status');
    expect(sent).toEqual({ token: TOKEN, password: PASSWORD, repeatPassword: PASSWORD });
  });

  it('refuses two different entries and a short password at their fields without sending', async () => {
    let calls = 0;
    server.use(http.post(SET_PASSWORD_URL, () => ((calls += 1), new HttpResponse(null, { status: 204 }))));
    const user = await openLink();

    await user.type(screen.getByLabelText('Password'), 'short');
    await user.type(screen.getByLabelText('Repeat the password'), 'shorter{Enter}');

    expect(await screen.findByText('The password must be 12 to 128 characters long.')).toBeInTheDocument();
    expect(screen.getByText('The two passwords differ.')).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText('Password')).toHaveFocus());
    expect(screen.getByLabelText('Repeat the password')).toHaveAttribute('aria-invalid', 'true');
    expect(calls).toBe(0);
  });

  it('shows the server refusal at its field', async () => {
    server.use(http.post(SET_PASSWORD_URL, () => problem(400, 'validation', { password: ['validation.password-length'] })));
    const user = await openLink();

    await user.type(screen.getByLabelText('Password'), PASSWORD);
    await user.type(screen.getByLabelText('Repeat the password'), `${PASSWORD}{Enter}`);

    expect(await screen.findByText('The password must be 12 to 128 characters long.')).toBeInTheDocument();
  });

  it('says the link is no longer valid and sets nothing', async () => {
    server.use(http.post(SET_PASSWORD_URL, () => problem(409, 'setup-link.invalid')));
    const user = await openLink();

    await user.type(screen.getByLabelText('Password'), PASSWORD);
    await user.type(screen.getByLabelText('Repeat the password'), `${PASSWORD}{Enter}`);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('This link is no longer valid. Ask your Administrator for a new one.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(screen.queryByLabelText('Password')).not.toBeInTheDocument();
  });

  it('says a link without its secret is no longer valid', async () => {
    await openLink('');

    expect(screen.getByRole('alert')).toHaveTextContent('This link is no longer valid.');
  });

  it('shows saving, then a server error that is announced', async () => {
    let release!: () => void;
    const answer = new Promise<void>((resolve) => (release = resolve)); // held while saving is asserted (as B-53)
    server.use(
      http.post(SET_PASSWORD_URL, async () => {
        await answer;
        return HttpResponse.error();
      }),
    );
    const user = await openLink();

    await user.type(screen.getByLabelText('Password'), PASSWORD);
    await user.type(screen.getByLabelText('Repeat the password'), `${PASSWORD}{Enter}`);
    expect(screen.getByRole('button', { name: 'Saving…' })).toBeDisabled();
    release();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('The password could not be set. Please try again.');
  });

  it('works in Turkish', async () => {
    await openLink(`#t=${TOKEN}`, 'tr');

    expect(screen.getByLabelText('Parolayı tekrarlayın')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Parolayı belirle' })).toBeInTheDocument();
  });
});

describe('Set your password while signed in (spec 0005, review round 1, L-3)', () => {
  async function openSignedIn(language?: string) {
    server.use(sessionContinues(), meReturns(ada));
    const { i18n } = renderApp(undefined, { route: `/set-password#t=${TOKEN}` });
    if (language) await i18n.changeLanguage(language);
    return userEvent.setup();
  }

  it('says who is signed in, and after signing out the same link sets the password', async () => {
    let sent: unknown;
    server.use(
      http.post(SET_PASSWORD_URL, async ({ request }) => {
        sent = await request.json();
        return new HttpResponse(null, { status: 204 });
      }),
    );
    const user = await openSignedIn();

    expect(await screen.findByRole('heading', { name: 'Set your password' })).toBeInTheDocument();
    expect(screen.getByText('You are signed in as Ada Admin. Sign out to use this link.')).toHaveAttribute('role', 'status');
    expect(screen.queryByLabelText('Password')).not.toBeInTheDocument();
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Sign out' }));
    await user.type(await screen.findByLabelText('Password'), PASSWORD);
    await user.type(screen.getByLabelText('Repeat the password'), `${PASSWORD}{Enter}`);

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(sent).toEqual({ token: TOKEN, password: PASSWORD, repeatPassword: PASSWORD });
  });

  it('says it in Turkish', async () => {
    await openSignedIn('tr');

    expect(await screen.findByRole('heading', { name: 'Parolanızı belirleyin' })).toBeInTheDocument();
    expect(screen.getByText('Ada Admin olarak oturum açtınız. Bu bağlantıyı kullanmak için çıkış yapın.')).toHaveAttribute('role', 'status');
    expect(screen.getByRole('button', { name: 'Çıkış yap' })).toBeInTheDocument();
  });
});
