import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { SECOND_FACTOR_URL } from '../auth/AuthProvider';
import { ada, codeStep, codeStepFails, meReturns, signInPending } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

const en = { email: 'E-mail address', password: 'Password', signIn: 'Sign in', heading: 'Enter your code', code: 'Code from your authenticator app', submit: 'Continue' };

async function reachCodeStep(labels = en) {
  const user = userEvent.setup();
  await screen.findByRole('heading', { name: labels.signIn });
  await user.type(screen.getByLabelText(labels.email), 'ada@acme.test');
  await user.type(screen.getByLabelText(labels.password), 'correct horse battery');
  await user.click(screen.getByRole('button', { name: labels.signIn }));
  await screen.findByRole('heading', { name: labels.heading });
  return user;
}

describe('Code screen (spec 0004, AC-3, AC-5, AC-6, AC-9)', () => {
  it('asks for the code after the password and then signs in', async () => {
    server.use(signInPending('PendingSecondFactor'), codeStep('123456'), meReturns(ada));
    renderApp();
    const user = await reachCodeStep();

    await user.type(screen.getByLabelText(en.code), '123456');
    await user.click(screen.getByRole('button', { name: en.submit }));

    expect(await screen.findByRole('heading', { name: 'Welcome, Ada Admin' })).toBeInTheDocument();
  });

  it('labels the code field for digits and one-time-code autofill', async () => {
    server.use(signInPending('PendingSecondFactor'));
    renderApp();
    const user = await reachCodeStep();
    const field = screen.getByLabelText(en.code);

    expect(field).toHaveAttribute('autocomplete', 'one-time-code');
    expect(field).toHaveAttribute('inputmode', 'numeric');
    await user.type(field, '12a3 456789');
    expect(field).toHaveValue('123456');
  });

  it('announces a wrong code and moves focus to the message', async () => {
    server.use(signInPending('PendingSecondFactor'), codeStep('123456'));
    renderApp();
    const user = await reachCodeStep();

    await user.type(screen.getByLabelText(en.code), '000000');
    await user.click(screen.getByRole('button', { name: en.submit }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('That code is not correct. Check the app and try again.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(screen.getByLabelText(en.code)).toHaveAttribute('aria-invalid', 'true');
  });

  it('announces an empty code without calling the server', async () => {
    server.use(signInPending('PendingSecondFactor'), codeStepFails(500, 'unexpected'));
    renderApp();
    const user = await reachCodeStep();

    await user.click(screen.getByRole('button', { name: en.submit }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Enter the code.');
  });

  it("shows spec 0002's locked message", async () => {
    server.use(signInPending('PendingSecondFactor'), codeStepFails(423, 'auth.locked'));
    renderApp();
    const user = await reachCodeStep();

    await user.type(screen.getByLabelText(en.code), '123456');
    await user.click(screen.getByRole('button', { name: en.submit }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Too many failed attempts. Please try again later.');
  });

  it('announces a server error', async () => {
    server.use(signInPending('PendingSecondFactor'), http.post(SECOND_FACTOR_URL, () => HttpResponse.error()));
    renderApp();
    const user = await reachCodeStep();

    await user.type(screen.getByLabelText(en.code), '123456');
    await user.click(screen.getByRole('button', { name: en.submit }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong. Please try again.');
  });

  it('shows the checking state while the code is verified', async () => {
    server.use(
      signInPending('PendingSecondFactor'),
      http.post(SECOND_FACTOR_URL, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );
    renderApp();
    const user = await reachCodeStep();

    await user.type(screen.getByLabelText(en.code), '123456');
    await user.click(screen.getByRole('button', { name: en.submit }));

    expect(await screen.findByRole('button', { name: 'Checking…' })).toBeDisabled();
  });

  it('switches to a recovery code from the keyboard and signs in with it', async () => {
    server.use(signInPending('PendingSecondFactor'), codeStep(), meReturns(ada));
    renderApp();
    const user = await reachCodeStep();

    screen.getByRole('button', { name: 'Use a recovery code instead' }).focus();
    await user.keyboard('{Enter}');
    const field = screen.getByLabelText('Recovery code');
    await waitFor(() => expect(field).toHaveFocus());
    await user.keyboard('0a1b2-c3d4e{Enter}');

    expect(await screen.findByRole('heading', { name: 'Welcome, Ada Admin' })).toBeInTheDocument();
  });

  it('goes back to Sign in when cancelled', async () => {
    server.use(signInPending('PendingSecondFactor'));
    renderApp();
    const user = await reachCodeStep();

    await user.click(screen.getByRole('button', { name: 'Cancel and sign out' }));

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
  });

  it('keeps nothing across a reload: the pending sign-in starts again at Sign in', async () => {
    server.use(signInPending('PendingSecondFactor'));
    const first = renderApp();
    await reachCodeStep();
    first.unmount();

    renderApp();

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
  });

  it('works in Turkish', async () => {
    server.use(signInPending('PendingSecondFactor'), codeStep('123456'));
    const { i18n } = renderApp();
    await i18n.changeLanguage('tr');
    const user = await reachCodeStep({
      email: 'E-posta adresi',
      password: 'Parola',
      signIn: 'Giriş yap',
      heading: 'Kodunuzu girin',
      code: 'Doğrulama uygulamanızdaki kod',
      submit: 'Devam et',
    });

    await user.type(screen.getByLabelText('Doğrulama uygulamanızdaki kod'), '000000');
    await user.click(screen.getByRole('button', { name: 'Devam et' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Bu kod doğru değil. Uygulamayı kontrol edip tekrar deneyin.');
    expect(screen.getByRole('button', { name: 'Bunun yerine kurtarma kodu kullan' })).toBeInTheDocument();
  });
});
