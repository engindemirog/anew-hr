import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { ada, enrolmentConfirms, enrolmentStarts, meReturns, recoveryCodes, signInPending } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function reachRecoveryCodes(language: 'en' | 'tr' = 'en') {
  server.use(signInPending('PendingEnrolment'), enrolmentStarts(), enrolmentConfirms(), meReturns(ada));
  const { i18n } = renderApp();
  if (language === 'tr') await i18n.changeLanguage('tr');
  const user = userEvent.setup();
  const labels =
    language === 'en'
      ? { email: 'E-mail address', password: 'Password', signIn: 'Sign in', code: 'Code from your authenticator app' }
      : { email: 'E-posta adresi', password: 'Parola', signIn: 'Giriş yap', code: 'Doğrulama uygulamanızdaki kod' };
  await screen.findByRole('heading', { name: labels.signIn });
  await user.type(screen.getByLabelText(labels.email), 'ada@acme.test');
  await user.type(screen.getByLabelText(labels.password), 'correct horse battery');
  await user.click(screen.getByRole('button', { name: labels.signIn }));
  await user.type(await screen.findByLabelText(labels.code), '123456{Enter}');
  return user;
}

describe('Recovery codes screen (spec 0004, AC-2, AC-9)', () => {
  it('lists the 10 codes as text', async () => {
    await reachRecoveryCodes();

    const list = await screen.findByRole('list', { name: 'Recovery codes' });
    expect(list.textContent).toBe(recoveryCodes.join(''));
  });

  it('continues only after the saved confirmation, from the keyboard', async () => {
    const user = await reachRecoveryCodes();
    const proceed = await screen.findByRole('button', { name: 'Continue' });
    expect(proceed).toBeDisabled();

    screen.getByRole('checkbox', { name: 'I have saved these recovery codes' }).focus();
    await user.keyboard(' ');
    expect(proceed).toBeEnabled();
    await user.tab();
    expect(proceed).toHaveFocus();
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('heading', { name: 'Welcome, Ada Admin' })).toBeInTheDocument();
  });

  it('copies the codes as text and announces it', async () => {
    const user = await reachRecoveryCodes();

    await user.click(await screen.findByRole('button', { name: 'Copy the codes' }));

    expect(await navigator.clipboard.readText()).toBe(recoveryCodes.join('\n'));
    expect(screen.getByText('The codes are copied.')).toHaveAttribute('role', 'status');
  });

  it('works in Turkish', async () => {
    await reachRecoveryCodes('tr');

    expect(await screen.findByRole('heading', { name: 'Kurtarma kodlarınızı saklayın' })).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: 'Bu kurtarma kodlarını sakladım' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Devam et' })).toBeDisabled();
  });
});
