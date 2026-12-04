import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { ada, meReturns, sam, sessionContinues, usersReturn } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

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

  it('gives an Administrator Dashboard and Users, and marks the current item', async () => {
    await signedIn();
    const nav = screen.getByRole('navigation', { name: 'Main' });
    const links = within(nav).getAllByRole('link');
    expect(links.map((link) => link.textContent)).toEqual(['Dashboard', 'Users']);
    expect(within(nav).getByRole('link', { name: 'Dashboard' })).toHaveAttribute('aria-current', 'page');
    expect(within(nav).getByRole('link', { name: 'Users' })).not.toHaveAttribute('aria-current');

    await userEvent.click(within(nav).getByRole('link', { name: 'Users' }));
    expect(within(nav).getByRole('link', { name: 'Users' })).toHaveAttribute('aria-current', 'page');
    expect(within(nav).getByRole('link', { name: 'Dashboard' })).not.toHaveAttribute('aria-current');
  });

  it('gives any other role only Dashboard', async () => {
    await signedIn(sam);
    const nav = screen.getByRole('navigation', { name: 'Main' });
    expect(within(nav).getAllByRole('link').map((link) => link.textContent)).toEqual(['Dashboard']);
  });

  it('shows the navigation in Turkish', async () => {
    const { i18n } = await signedIn();
    await i18n.changeLanguage('tr');
    const nav = await screen.findByRole('navigation', { name: 'Ana menü' });
    expect(within(nav).getAllByRole('link').map((link) => link.textContent)).toEqual(['Pano', 'Kullanıcılar']);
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

  it('closes when a destination is chosen', async () => {
    await signedIn();
    const user = userEvent.setup();
    const button = screen.getByRole('button', { name: 'Open menu' });
    await user.click(button);
    await user.click(screen.getByRole('link', { name: 'Users' }));
    expect(button).toHaveAttribute('aria-expanded', 'false');
  });
});
