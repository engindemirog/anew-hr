import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { delay, http, HttpResponse } from 'msw';
import { USERS_URL } from '../pages/UsersPage';
import { SYSTEM_STATUS_URL } from '../system/useSystemStatus';
import { ada, meReturns, problem, sam, sessionContinues, usersReturn } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { degraded, healthy, server, statusFails, statusReturns } from '../test/server';

async function signedIn(user = ada, route = '/') {
  server.use(sessionContinues(), meReturns(user), usersReturn([]));
  const rendered = renderApp(undefined, { route });
  await screen.findByRole('navigation', { name: 'Main' });
  return rendered;
}

const topBar = () => screen.getByRole('banner');

describe('signed-in frame (spec 0003, AC-1, AC-2)', () => {
  it('shows the sidebar: mark, navigation and a footer with version and organization', async () => {
    await signedIn();
    expect(screen.getByRole('heading', { level: 1, name: 'ANEW HR' })).toBeInTheDocument();
    const footer = document.querySelector('.sidebar-footer');
    await within(footer as HTMLElement).findByText(/ANEW HR v0\.1\.0/);
    expect(footer).toHaveTextContent(/Acme/);
  });

  it('shows the top bar: screen title, name and role, initials, language switch and sign out', async () => {
    await signedIn();
    const bar = topBar();
    expect(within(bar).getByText('Dashboard')).toHaveClass('topbar-title');
    expect(within(bar).getByText('Ada Admin (Administrator)')).toBeInTheDocument();
    expect(bar.querySelector('.avatar')).toHaveTextContent('AA');
    expect(within(bar).getByRole('group', { name: 'Language' })).toBeInTheDocument();
    expect(within(bar).getByRole('button', { name: 'Sign out' })).toBeInTheDocument();
  });

  it('names the screen in the title as the route changes', async () => {
    await signedIn(ada, '/users');
    expect(within(topBar()).getByText('Users')).toHaveClass('topbar-title');
  });

  it('takes the initials in the current language', async () => {
    const { i18n } = await signedIn({ ...ada, fullName: 'ılgın şen' });
    await i18n.changeLanguage('tr');
    expect(await within(topBar()).findByText('ılgın şen (Yönetici)')).toBeInTheDocument();
    expect(topBar().querySelector('.avatar')).toHaveTextContent('IŞ');
  });

  // Spec 0006 adds Languages for Administrators (plan 0006, A-9), spec 0013 Engine provider after it (plan 0013,
  // Amendments), spec 0023 Integration keys after that, spec 0024 Webhooks after that; the rest is checked as before.
  it('gives an Administrator Dashboard and Users, and marks the current item', async () => {
    await signedIn();
    const nav = screen.getByRole('navigation', { name: 'Main' });
    const links = within(nav).getAllByRole('link');
    expect(links.map((link) => link.textContent)).toEqual(['Dashboard', 'Users', 'Languages', 'Engine provider', 'Integration keys', 'Webhooks', 'My security']);
    expect(within(nav).getByRole('link', { name: 'Dashboard' })).toHaveAttribute('aria-current', 'page');
    expect(within(nav).getByRole('link', { name: 'Users' })).not.toHaveAttribute('aria-current');

    await userEvent.click(within(nav).getByRole('link', { name: 'Users' }));
    expect(within(nav).getByRole('link', { name: 'Users' })).toHaveAttribute('aria-current', 'page');
    expect(within(nav).getByRole('link', { name: 'Dashboard' })).not.toHaveAttribute('aria-current');
  });

  it('gives any other role Dashboard and My security, not Users', async () => {
    await signedIn(sam);
    const nav = screen.getByRole('navigation', { name: 'Main' });
    expect(within(nav).getAllByRole('link').map((link) => link.textContent)).toEqual(['Dashboard', 'My security']);
  });

  it('shows the navigation in Turkish', async () => {
    const { i18n } = await signedIn();
    await i18n.changeLanguage('tr');
    const nav = await screen.findByRole('navigation', { name: 'Ana menü' });
    expect(within(nav).getAllByRole('link').map((link) => link.textContent)).toEqual(['Pano', 'Kullanıcılar', 'Diller', 'Motor sağlayıcısı', 'Entegrasyon anahtarları', "Webhook'lar", 'Güvenliğim']);
  });
});

describe('skip link (spec 0003, AC-8)', () => {
  it('is the first Tab stop and moves focus to the main content', async () => {
    await signedIn();
    const user = userEvent.setup();

    await user.tab();
    const skip = screen.getByRole('link', { name: 'Skip to content' });
    expect(skip).toHaveFocus();
    await user.keyboard('{Enter}');

    expect(screen.getByRole('main')).toHaveFocus();
    expect(screen.getByRole('main')).toHaveAttribute('id', 'main-content');
  });
});

describe('narrow navigation (spec 0003, AC-9)', () => {
  it('opens behind the menu button, closes with Escape and returns focus', async () => {
    await signedIn();
    const user = userEvent.setup();
    const button = screen.getByRole('button', { name: 'Open menu' });
    expect(button).toHaveAttribute('aria-expanded', 'false');
    const controlled = document.getElementById(button.getAttribute('aria-controls') ?? '');
    expect(controlled).toContainElement(screen.getByRole('navigation', { name: 'Main' }));

    await user.click(button);
    expect(button).toHaveAttribute('aria-expanded', 'true');
    expect(button).toHaveAccessibleName('Close menu');
    expect(screen.getByRole('link', { name: 'Dashboard' })).toHaveFocus();

    await user.keyboard('{Escape}');
    expect(button).toHaveAttribute('aria-expanded', 'false');
    expect(button).toHaveFocus();
  });

  it('keeps Tab inside the open drawer and makes the covered page inert', async () => {
    await signedIn();
    const user = userEvent.setup();
    const button = screen.getByRole('button', { name: 'Open menu' });
    await user.click(button);
    const covered = document.querySelector('.app-body') as HTMLElement;
    expect(covered).toHaveAttribute('inert');

    expect(screen.getByRole('link', { name: 'Dashboard' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('link', { name: 'Users' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('link', { name: 'Languages' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('link', { name: 'Engine provider' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('link', { name: 'Integration keys' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('link', { name: 'Webhooks' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('link', { name: 'My security' })).toHaveFocus();
    await user.tab(); // past the last destination: back to the first, never onto the covered page
    expect(screen.getByRole('link', { name: 'Dashboard' })).toHaveFocus();
    await user.tab({ shift: true });
    expect(screen.getByRole('link', { name: 'My security' })).toHaveFocus();

    await user.keyboard('{Escape}');
    expect(covered).not.toHaveAttribute('inert');
  });

  it('closes when the backdrop beside it is tapped, returning focus', async () => {
    await signedIn();
    const user = userEvent.setup();
    const button = screen.getByRole('button', { name: 'Open menu' });
    await user.click(button);
    await user.click(document.querySelector('.menu-backdrop') as HTMLElement);
    expect(button).toHaveAttribute('aria-expanded', 'false');
    expect(button).toHaveFocus();
    expect(document.querySelector('.menu-backdrop')).toBeNull();
  });

  it('closes when a destination is chosen and returns focus to the menu button', async () => {
    await signedIn();
    const user = userEvent.setup();
    const button = screen.getByRole('button', { name: 'Open menu' });
    await user.click(button);
    await user.click(screen.getByRole('link', { name: 'Users' }));
    expect(button).toHaveAttribute('aria-expanded', 'false');
    expect(button).toHaveFocus();
  });
});

describe('Dashboard status card (spec 0003, AC-3)', () => {
  const card = () => within(screen.getByRole('main')).getByRole('region', { name: 'System status' });

  it('shows the healthy state as a green badge in a card, from one shared request', async () => {
    let requests = 0;
    server.use(http.get(SYSTEM_STATUS_URL, () => (requests++, HttpResponse.json(healthy))));
    await signedIn();
    expect(await within(card()).findByText('All systems running')).toHaveClass('status-badge-healthy');
    expect(card()).toHaveClass('card');
    expect(within(card()).getByText('Version 0.1.0')).toBeInTheDocument();
    expect(requests).toBe(1);
  });

  it('shows loading, then degraded as an amber badge', async () => {
    let release!: () => void;
    // The answer is held while loading is asserted, then released for the degraded part (B-53).
    const answer = new Promise<void>((resolve) => (release = resolve));
    server.use(http.get(SYSTEM_STATUS_URL, async () => (await answer, HttpResponse.json(degraded))));
    await signedIn();
    expect(within(card()).getByText('Checking system status…')).toHaveClass('status-badge-loading');
    release();
    expect(await within(card()).findByText('Running with problems')).toHaveClass('status-badge-degraded');
  });

  it('shows the error as a red badge with a retry that asks again', async () => {
    server.use(statusFails());
    await signedIn();
    expect(await within(card()).findByText('The system could not be reached.')).toHaveClass('status-badge-error');
    server.use(statusReturns(healthy));
    await userEvent.click(within(card()).getByRole('button', { name: 'Try again' }));
    expect(await within(card()).findByText('All systems running')).toHaveClass('status-badge-healthy');
  });

  it('is on the Dashboard only', async () => {
    await signedIn(ada, '/users');
    await screen.findByRole('table');
    expect(screen.queryByRole('region', { name: 'System status' })).not.toBeInTheDocument();
  });
});

describe('Users screen cards (spec 0003, AC-4)', () => {
  const users = [
    { id: '1', fullName: 'Ada Admin', email: 'ada@acme.test', role: 'Admin' },
    { id: '2', fullName: 'Sam Staff', email: 'sam@acme.test', role: 'Employee' },
  ];

  it('shows the list as a table in a card with role badges', async () => {
    server.use(sessionContinues(), meReturns(ada), usersReturn(users));
    renderApp(undefined, { route: '/users' });
    const table = await screen.findByRole('table', { name: 'Users of Acme' });
    expect(table.closest('.card')).not.toBeNull();
    expect(within(table).getByText('Administrator')).toHaveClass('role-badge', 'role-badge-Admin');
    expect(within(table).getByText('Employee')).toHaveClass('role-badge', 'role-badge-Employee');
  });

  it('shows loading as a card', async () => {
    server.use(sessionContinues(), meReturns(ada), http.get(USERS_URL, async () => (await delay('infinite'), HttpResponse.json({ users: [] }))));
    renderApp(undefined, { route: '/users' });
    expect(await screen.findByText('Loading users…')).toHaveClass('state-card');
  });

  it('shows the error as an error card with retry', async () => {
    server.use(sessionContinues(), meReturns(ada), http.get(USERS_URL, () => HttpResponse.error()));
    renderApp(undefined, { route: '/users' });
    expect(await screen.findByText('The users could not be loaded.')).toHaveClass('state-card', 'state-card-error');
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument();
  });

  it('shows no-permission as a tinted card', async () => {
    server.use(sessionContinues(), meReturns(sam), http.get(USERS_URL, () => problem(403, 'auth.forbidden')));
    renderApp(undefined, { route: '/users' });
    expect(await screen.findByText('You do not have permission to see the users.')).toHaveClass('state-card', 'state-card-tinted');
  });
});
