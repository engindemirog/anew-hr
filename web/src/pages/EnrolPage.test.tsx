import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { enrolmentConfirms, enrolmentStartFails, enrolmentStarts, meReturns, ada, signInPending, recoveryCodes, problem } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { http } from 'msw';
import { ME_URL } from '../auth/AuthProvider';

async function reachEnrolment(labels = { email: 'E-mail address', password: 'Password', signIn: 'Sign in', heading: 'Set up your second factor' }) {
  const user = userEvent.setup();
  await screen.findByRole('heading', { name: labels.signIn });
  await user.type(screen.getByLabelText(labels.email), 'ada@acme.test');
  await user.type(screen.getByLabelText(labels.password), 'correct horse battery');
  await user.click(screen.getByRole('button', { name: labels.signIn }));
  await screen.findByRole('heading', { name: labels.heading });
  return user;
}

describe('Enrol screen (spec 0004, AC-1, AC-2, AC-9)', () => {
  it('takes a mandatory role from the password straight to enrolment, with nothing else to reach', async () => {
    server.use(signInPending('PendingEnrolment'), enrolmentStarts(), http.get(ME_URL, () => problem(403, 'auth.second-factor-required')));
    renderApp();
    await reachEnrolment();

    expect(screen.queryByRole('navigation', { name: 'Main' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link')).not.toBeInTheDocument();
  });

  it('shows the key as a scannable image and as typed text', async () => {
    server.use(signInPending('PendingEnrolment'), enrolmentStarts());
    renderApp();
    await reachEnrolment();

    const image = await screen.findByRole('img', { name: /QR code for your authenticator app.*type the key shown below/ });
    expect(image.getAttribute('src')).toMatch(/^data:image\/svg\+xml/);
    // Review round 1, I-5: the typed key sits in a group named by its instruction, not on a <code> that cannot be named.
    expect(screen.getByRole('group', { name: 'Or type this key into the app:' })).toHaveTextContent('GEZD GNBV GY3T QOJQ GEZD GNBV GY3T QOJQ');
    expect(screen.getByLabelText('Code from your authenticator app')).toHaveAttribute('autocomplete', 'one-time-code');
  });

  it('announces a wrong code and stays on enrolment', async () => {
    server.use(signInPending('PendingEnrolment'), enrolmentStarts(), enrolmentConfirms());
    renderApp();
    const user = await reachEnrolment();

    await user.type(await screen.findByLabelText('Code from your authenticator app'), '000000');
    await user.click(screen.getByRole('button', { name: 'Turn on' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('That code is not correct. Check the app and try again.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(screen.getByRole('heading', { name: 'Set up your second factor' })).toBeInTheDocument();
  });

  it('announces a server error and tries again', async () => {
    server.use(signInPending('PendingEnrolment'), enrolmentStartFails());
    renderApp();
    const user = await reachEnrolment();

    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong. Please try again.');
    server.use(enrolmentStarts());
    await user.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('GEZD GNBV GY3T QOJQ GEZD GNBV GY3T QOJQ')).toBeInTheDocument();
  });

  it('completes with a current code, then shows the recovery codes before Home', async () => {
    server.use(signInPending('PendingEnrolment'), enrolmentStarts(), enrolmentConfirms(), meReturns(ada));
    renderApp();
    const user = await reachEnrolment();

    await user.type(await screen.findByLabelText('Code from your authenticator app'), '123456');
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('heading', { name: 'Save your recovery codes' })).toBeInTheDocument();
    expect(screen.getAllByRole('listitem')).toHaveLength(recoveryCodes.length);
  });

  it('works in Turkish', async () => {
    server.use(signInPending('PendingEnrolment'), enrolmentStarts());
    const { i18n } = renderApp();
    await i18n.changeLanguage('tr');
    await reachEnrolment({ email: 'E-posta adresi', password: 'Parola', signIn: 'Giriş yap', heading: 'İkinci adımı kurun' });

    expect(await screen.findByRole('img', { name: /Tarayamıyorsanız aşağıdaki anahtarı yazın/ })).toBeInTheDocument();
    expect(screen.getByText('Ya da bu anahtarı uygulamaya yazın:')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Aç' })).toBeInTheDocument();
  });
});
