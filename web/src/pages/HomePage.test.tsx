import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { SIGN_OUT_URL } from '../auth/AuthProvider';
import { ada, meReturns, sam, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

describe('Home and sign out (spec 0002, AC-1, AC-7, AC-10)', () => {
  it('shows name, organization and role, and the Users link for an Administrator', async () => {
    server.use(sessionContinues(), meReturns(ada));
    renderApp();

    expect(await screen.findByRole('heading', { name: 'Welcome, Ada Admin' })).toBeInTheDocument();
    expect(screen.getByText('Acme')).toBeInTheDocument();
    expect(screen.getByText('Administrator')).toHaveClass('role-badge');
    const nav = screen.getByRole('navigation', { name: 'Main' });
    expect(within(nav).getByRole('link', { name: 'Users' })).toHaveAttribute('href', '/users');
  });

  it('offers no Users link to other roles', async () => {
    server.use(sessionContinues(), meReturns(sam));
    renderApp();

    await screen.findByRole('heading', { name: 'Welcome, Sam Staff' });
    expect(screen.getByText('Employee')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Users' })).not.toBeInTheDocument();
  });

  it('signs out from the keyboard and returns to Sign in', async () => {
    let signedOut = false;
    server.use(
      sessionContinues(),
      meReturns(ada),
      http.post(SIGN_OUT_URL, () => {
        signedOut = true;
        return new HttpResponse(null, { status: 204 });
      }),
    );
    renderApp();
    const user = userEvent.setup();
    await screen.findByRole('heading', { name: 'Welcome, Ada Admin' });

    screen.getByRole('button', { name: 'Sign out' }).focus();
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(signedOut).toBe(true);
    expect(screen.queryByText('Your session has ended. Please sign in again.')).not.toBeInTheDocument();
  });

  it('stays signed in and says so when sign out fails, then signs out on retry', async () => {
    // Review round 1, L-6: a failed sign-out used to show Sign in while the session lived on.
    let attempts = 0;
    server.use(
      sessionContinues(),
      meReturns(ada),
      http.post(SIGN_OUT_URL, () => (++attempts === 1 ? new HttpResponse(null, { status: 503 }) : new HttpResponse(null, { status: 204 }))),
    );
    renderApp();
    const user = userEvent.setup();
    await screen.findByRole('heading', { name: 'Welcome, Ada Admin' });

    await user.click(screen.getByRole('button', { name: 'Sign out' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Sign out did not complete. Check your connection and try again.');
    expect(screen.getByRole('heading', { name: 'Welcome, Ada Admin' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Sign out' }));
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(attempts).toBe(2);
  });

  it('shows Home in Turkish', async () => {
    server.use(sessionContinues(), meReturns(ada));
    const { i18n } = renderApp();
    await i18n.changeLanguage('tr');

    expect(await screen.findByRole('heading', { name: 'Hoş geldiniz, Ada Admin' })).toBeInTheDocument();
    expect(screen.getByText('Yönetici')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Çıkış yap' })).toBeInTheDocument();
  });
});
