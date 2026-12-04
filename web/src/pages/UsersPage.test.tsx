import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ada, meReturns, problem, sam, sessionContinues, usersReturn } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { USERS_URL } from './UsersPage';

const acmeUsers = [
  { id: '1', fullName: 'Ada Admin', email: 'ada@acme.test', role: 'Admin', status: 'Active' },
  { id: '2', fullName: 'Hana Hr', email: 'hana@acme.test', role: 'HrManager', status: 'Invited' },
];

describe('Users screen (spec 0002, AC-8, AC-10)', () => {
  // Spec 0005 adds the status column (plan 0005, A-6); name, e-mail and role are checked as before.
  it('lists the organization users with name, e-mail, role and status', async () => {
    server.use(sessionContinues(), meReturns(ada), usersReturn(acmeUsers));
    renderApp(undefined, { route: '/users' });

    const table = await screen.findByRole('table', { name: 'Users of Acme' });
    const rows = within(table).getAllByRole('row').slice(1);
    expect(rows.map((row) => within(row).getAllByRole('cell').map((cell) => cell.textContent))).toEqual([
      ['Ada Admin', 'ada@acme.test', 'Administrator', 'Active'],
      ['Hana Hr', 'hana@acme.test', 'HR Manager', 'Invited'],
    ]);
  });

  it('puts the table in a labelled region the keyboard can focus to scroll it sideways (spec 0005, VERIFY round 1, M-1)', async () => {
    server.use(sessionContinues(), meReturns(ada), usersReturn(acmeUsers));
    const { i18n } = renderApp(undefined, { route: '/users' });
    await screen.findByRole('table', { name: 'Users of Acme' });

    const region = screen.getByRole('region', { name: 'Users of Acme' });
    expect(region).toHaveAttribute('tabindex', '0');
    expect(region).toHaveClass('table-scroll');
    expect(within(region).getByRole('table')).toBeInTheDocument();
    expect(region.parentElement).toHaveClass('table-card');

    await i18n.changeLanguage('tr');
    expect(await screen.findByRole('region', { name: i18n.t('users.caption', { organization: 'Acme' }) })).toBe(region);
  });

  it('shows the loading state', async () => {
    server.use(
      sessionContinues(),
      meReturns(ada),
      http.get(USERS_URL, async () => {
        await delay('infinite');
        return HttpResponse.json({ users: [] });
      }),
    );
    renderApp(undefined, { route: '/users' });
    await screen.findByRole('heading', { name: 'Users' });
    expect(within(screen.getByRole('region', { name: 'Users' })).getByRole('status')).toHaveTextContent('Loading users…');
  });

  it('shows the no-permission state to any other role', async () => {
    server.use(sessionContinues(), meReturns(sam), http.get(USERS_URL, () => problem(403, 'auth.forbidden')));
    renderApp(undefined, { route: '/users' });
    expect(await screen.findByText('You do not have permission to see the users.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('shows the error state and retries from the keyboard', async () => {
    server.use(sessionContinues(), meReturns(ada), http.get(USERS_URL, () => HttpResponse.error()));
    renderApp(undefined, { route: '/users' });
    const user = userEvent.setup();

    expect(await screen.findByText('The users could not be loaded.')).toBeInTheDocument();
    server.use(usersReturn(acmeUsers));
    within(screen.getByRole('region', { name: 'Users' })).getByRole('button', { name: 'Try again' }).focus();
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('table', { name: 'Users of Acme' })).toBeInTheDocument();
  });

  it('shows the list in Turkish', async () => {
    server.use(sessionContinues(), meReturns(ada), usersReturn(acmeUsers));
    const { i18n } = renderApp(undefined, { route: '/users' });
    await i18n.changeLanguage('tr');

    expect(await screen.findByRole('table', { name: 'Acme kullanıcıları' })).toBeInTheDocument();
    expect(screen.getByText('İK Müdürü')).toBeInTheDocument();
  });
});
