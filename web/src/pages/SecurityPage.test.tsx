import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { disableAccepts, enrolmentConfirms, enrolmentStarts, meReturns, sam, ada, securityStatus, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function openSecurity() {
  const user = userEvent.setup();
  await user.click(await screen.findByRole('link', { name: 'My security' }));
  await screen.findByRole('heading', { name: 'My security' });
  return user;
}

describe('My security (spec 0004, AC-7, AC-9)', () => {
  it('switches the second factor on through enrolment and shows the codes left', async () => {
    server.use(sessionContinues(), meReturns(sam), securityStatus({ enabled: false, mandatory: false, recoveryCodesLeft: 0 }), enrolmentStarts(), enrolmentConfirms({ atSignIn: false }));
    renderApp();
    const user = await openSecurity();

    expect(await screen.findByText('Off: signing in needs only your password.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Switch on' }));
    await user.type(await screen.findByLabelText('Code from your authenticator app'), '123456{Enter}');
    await user.click(await screen.findByRole('checkbox', { name: 'I have saved these recovery codes' }));
    server.use(securityStatus({ enabled: true, mandatory: false, recoveryCodesLeft: 10 }));
    await user.click(screen.getByRole('button', { name: 'Continue' }));

    expect(await screen.findByText('10 recovery codes left.')).toBeInTheDocument();
    expect(screen.getByText('The second factor is on.').closest('[role="status"]')).toHaveAttribute('aria-live', 'polite');
  });

  it('switches it off with a current code after a wrong one', async () => {
    server.use(sessionContinues(), meReturns(sam), securityStatus({ enabled: true, mandatory: false, recoveryCodesLeft: 1 }), disableAccepts('123456'));
    renderApp();
    const user = await openSecurity();

    expect(await screen.findByText('1 recovery code left.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Switch off' }));
    const field = screen.getByLabelText('Code from your authenticator app');
    await waitFor(() => expect(field).toHaveFocus());
    await user.keyboard('000000{Enter}');
    expect(await screen.findByRole('alert')).toHaveTextContent('That code is not correct. Check the app and try again.');

    server.use(securityStatus({ enabled: false, mandatory: false, recoveryCodesLeft: 0 }));
    await user.clear(field);
    await user.type(field, '123456{Enter}');

    expect(await screen.findByText('Off: signing in needs only your password.')).toBeInTheDocument();
    expect(screen.getByText('The second factor is off.').closest('[role="status"]')).toHaveAttribute('aria-live', 'polite');
  });

  it('offers no switch-off to a mandatory role', async () => {
    server.use(sessionContinues(), meReturns(ada), securityStatus({ enabled: true, mandatory: true, recoveryCodesLeft: 10 }));
    renderApp();
    await openSecurity();

    expect(await screen.findByText('Your role requires the second factor, so it cannot be switched off.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Switch off' })).not.toBeInTheDocument();
  });

  it('is a sidebar destination of the frame, named in the top bar and marked current (fix-4, A-12)', async () => {
    server.use(sessionContinues(), meReturns(sam), securityStatus({ enabled: false, mandatory: false, recoveryCodesLeft: 0 }));
    renderApp();
    await openSecurity();

    const nav = screen.getByRole('navigation', { name: 'Main' });
    expect(within(nav).getByRole('link', { name: 'My security' })).toHaveAttribute('aria-current', 'page');
    expect(document.querySelector('.topbar-title')).toHaveTextContent('My security');
  });

  it('works in Turkish', async () => {
    server.use(sessionContinues(), meReturns(sam), securityStatus({ enabled: true, mandatory: false, recoveryCodesLeft: 3 }));
    const { i18n } = renderApp();
    await i18n.changeLanguage('tr');
    const user = userEvent.setup();
    await user.click(await screen.findByRole('link', { name: 'Güvenliğim' }));

    expect(await screen.findByText('3 kurtarma kodu kaldı.')).toBeInTheDocument();
    expect(screen.getByText('Açık: her girişte doğrulama uygulamanızdan kod istenir.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kapat' })).toBeInTheDocument();
  });
});
