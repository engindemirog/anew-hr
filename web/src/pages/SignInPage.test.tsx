import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { SIGN_IN_URL } from '../auth/AuthProvider';
import { ada, meReturns, sessionEnded, signInFails, signInSucceeds } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function submit(email: string, password: string, labels = { email: 'E-mail address', password: 'Password', button: 'Sign in' }) {
  const user = userEvent.setup();
  await screen.findByRole('heading', { name: labels.button });
  if (email) await user.type(screen.getByLabelText(labels.email), email);
  if (password) await user.type(screen.getByLabelText(labels.password), password);
  await user.click(screen.getByRole('button', { name: labels.button }));
  return user;
}

describe('Sign in screen (spec 0002, AC-4, AC-5, AC-10)', () => {
  it('signs in and shows Home', async () => {
    server.use(signInSucceeds(), meReturns(ada));
    renderApp();
    await submit('ada@acme.test', 'correct horse battery');
    expect(await screen.findByRole('heading', { name: 'Welcome, Ada Admin' })).toBeInTheDocument();
  });

  it('announces invalid credentials and moves focus to the message', async () => {
    server.use(signInFails(401, 'auth.invalid-credentials'));
    renderApp();
    await submit('ada@acme.test', 'wrong password');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('The e-mail address or password is incorrect.');
    await waitFor(() => expect(alert).toHaveFocus());
  });

  it('announces the locked state', async () => {
    server.use(signInFails(423, 'auth.locked'));
    renderApp();
    await submit('ada@acme.test', 'correct horse battery');
    expect(await screen.findByRole('alert')).toHaveTextContent('Too many failed attempts. Please try again later.');
  });

  it('announces a server error', async () => {
    server.use(http.post(SIGN_IN_URL, () => HttpResponse.error()));
    renderApp();
    await submit('ada@acme.test', 'correct horse battery');
    expect(await screen.findByRole('alert')).toHaveTextContent('Signing in failed. Please try again.');
  });

  it('shows field errors tied to their fields', async () => {
    server.use(signInFails(400, 'validation', { email: ['validation.required'], password: ['validation.required'] }));
    renderApp();
    await submit('', '');

    const email = screen.getByLabelText('E-mail address');
    await waitFor(() => expect(email).toHaveFocus());
    expect(email).toHaveAccessibleDescription('This field is required.');
    expect(screen.getByLabelText('Password')).toHaveAccessibleDescription('This field is required.');
  });

  it('shows the submitting state', async () => {
    server.use(
      http.post(SIGN_IN_URL, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );
    renderApp();
    await submit('ada@acme.test', 'correct horse battery');
    expect(await screen.findByRole('button', { name: 'Signing in…' })).toBeDisabled();
  });

  it('shows the session-ended message after an expired session', async () => {
    server.use(sessionEnded());
    renderApp();
    const notice = await screen.findByText('Your session has ended. Please sign in again.');
    expect(notice).toHaveAttribute('role', 'status');
  });

  it('works in Turkish', async () => {
    server.use(signInFails(401, 'auth.invalid-credentials'));
    const { i18n } = renderApp();
    await i18n.changeLanguage('tr');
    await submit('ada@acme.test', 'wrong password', { email: 'E-posta adresi', password: 'Parola', button: 'Giriş yap' });
    expect(await screen.findByRole('alert')).toHaveTextContent('E-posta adresi veya parola hatalı.');
  });
});
