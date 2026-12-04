import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ada, aPosition, hilal, HILAL, meReturns, mert, positionOrganization, problem, sam, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { POSITIONS_URL } from './positionBadges';

const threePositions = [
  aPosition({ id: 'p-3', businessId: 'POZ-2026-003', title: 'Designer', unit: 'Product', hiringManager: null, status: 'Closed' }),
  aPosition({ id: 'p-2', businessId: 'POZ-2026-002', title: 'Data Engineer', unit: 'Data', status: 'Open' }),
  aPosition({ id: 'p-1', businessId: 'POZ-2026-001', title: 'Backend Developer', unit: 'Engineering', status: 'Draft' }),
];

const rowsOf = (table: HTMLElement) =>
  within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => within(row).getAllByRole('cell').map((cell) => cell.textContent));

describe('Positions screen (spec 0008, AC-4, AC-7, AC-8, AC-10)', () => {
  it('lists every position with id, title, unit, hiring manager and status, in the order the server gives (newest first)', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: threePositions }).handlers);
    const { container } = renderApp(undefined, { route: '/positions' });

    const table = await screen.findByRole('table', { name: 'Positions of Acme' });
    expect(rowsOf(table)).toEqual([
      ['POZ-2026-003', 'Designer', 'Product', 'None', 'Closed'],
      ['POZ-2026-002', 'Data Engineer', 'Data', 'Hilal Hiring', 'Open'],
      ['POZ-2026-001', 'Backend Developer', 'Engineering', 'Hilal Hiring', 'Draft'],
    ]);
    expect(within(table).getByText('POZ-2026-001')).toHaveClass('business-id');
    expect(within(table).getByRole('link', { name: 'Backend Developer' })).toHaveAttribute('href', '/positions/p-1');
    expect(rawKeysIn(container)).toEqual([]);
  });

  it("uses the positions table's own rules, not the users table's, so a long title wraps (VERIFY round 1, M-1)", async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: threePositions }).handlers);
    renderApp(undefined, { route: '/positions' });

    const table = await screen.findByRole('table', { name: 'Positions of Acme' });
    expect(table).toHaveClass('positions-table');
    expect(table).not.toHaveClass('users-table');
    expect(within(table).getByRole('link', { name: 'Backend Developer' }).closest('td')).toHaveClass('position-title-cell');
    expect(within(table).getByRole('cell', { name: 'Engineering' })).toHaveClass('position-text-cell');
  });

  it('shows each status as a badge with its word, never colour alone: Draft amber, Open green, Closed grey', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: threePositions }).handlers);
    renderApp(undefined, { route: '/positions' });
    const table = await screen.findByRole('table', { name: 'Positions of Acme' });

    expect(within(table).getByText('Draft')).toHaveClass('status-badge', 'position-status-Draft');
    expect(within(table).getByText('Open')).toHaveClass('status-badge', 'position-status-Open');
    expect(within(table).getByText('Closed')).toHaveClass('status-badge', 'position-status-Closed');
  });

  it.each([sena, mert])('offers New position to an HR role ($role), top right of the heading', async (user) => {
    server.use(sessionContinues(), meReturns(user), ...positionOrganization().handlers);
    renderApp(undefined, { route: '/positions' });

    const heading = await screen.findByRole('heading', { name: 'Positions', level: 2 });
    const newPosition = await screen.findByRole('link', { name: 'New position' });
    expect(newPosition).toHaveAttribute('href', '/positions/new');
    expect(newPosition).toHaveClass('button-primary');
    expect(heading.parentElement).toBe(newPosition.parentElement);
  });

  it('shows HR the empty state with New position', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: [] }).handlers);
    renderApp(undefined, { route: '/positions' });

    expect(await screen.findByText('No positions yet. Write up the first one with New position.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'New position' })).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('shows a hiring manager their own empty state and no New position (AC-7)', async () => {
    server.use(sessionContinues(), meReturns(hilal), ...positionOrganization({ positions: [] }).handlers);
    renderApp(undefined, { route: '/positions' });

    expect(await screen.findByText('No positions name you as hiring manager.')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'New position' })).not.toBeInTheDocument();
  });

  it('shows a hiring manager the positions the server gives them, with no New position (AC-7)', async () => {
    server.use(sessionContinues(), meReturns(hilal), ...positionOrganization({ positions: [aPosition({ hiringManager: HILAL })] }).handlers);
    renderApp(undefined, { route: '/positions' });

    const table = await screen.findByRole('table', { name: 'Positions of Acme' });
    expect(rowsOf(table)).toEqual([['POZ-2026-001', 'Backend Developer', 'Engineering', 'Hilal Hiring', 'Draft']]);
    expect(screen.queryByRole('link', { name: 'New position' })).not.toBeInTheDocument();
  });

  it('shows the loading state', async () => {
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.get(POSITIONS_URL, async () => {
        await delay('infinite');
        return HttpResponse.json({ positions: [] });
      }),
    );
    renderApp(undefined, { route: '/positions' });

    await screen.findByRole('heading', { name: 'Positions', level: 2 });
    expect(within(screen.getByRole('region', { name: 'Positions' })).getByRole('status')).toHaveTextContent('Loading positions…');
  });

  it('shows the error state and retries from the keyboard', async () => {
    server.use(sessionContinues(), meReturns(sena), http.get(POSITIONS_URL, () => HttpResponse.error()));
    renderApp(undefined, { route: '/positions' });
    const user = userEvent.setup();

    expect(await screen.findByText('The positions could not be loaded.')).toBeInTheDocument();
    server.use(...positionOrganization().handlers);
    screen.getByRole('button', { name: 'Try again' }).focus();
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('table', { name: 'Positions of Acme' })).toBeInTheDocument();
  });

  it.each([ada, sam])('shows the no-permission state on the positions address to $role (AC-8)', async (user) => {
    server.use(sessionContinues(), meReturns(user), http.get(POSITIONS_URL, () => problem(403, 'auth.forbidden')));
    renderApp(undefined, { route: '/positions' });

    expect(await screen.findByText('You do not have permission to see positions.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'New position' })).not.toBeInTheDocument();
  });

  it.each([ada, sam])('gives $role no Recruiting entry in the sidebar (AC-8)', async (user) => {
    server.use(sessionContinues(), meReturns(user));
    renderApp(undefined, { route: '/' });

    const nav = await screen.findByRole('navigation', { name: 'Main' });
    expect(within(nav).queryByRole('link', { name: 'Recruiting' })).not.toBeInTheDocument();
  });

  it.each([sena, mert, hilal])('gives $role the Recruiting entry, selected on the positions screen, with the top bar title', async (user) => {
    server.use(sessionContinues(), meReturns(user), ...positionOrganization().handlers);
    renderApp(undefined, { route: '/positions' });

    const nav = await screen.findByRole('navigation', { name: 'Main' });
    const recruiting = within(nav).getByRole('link', { name: 'Recruiting' });
    expect(recruiting).toHaveAttribute('href', '/positions');
    expect(recruiting).toHaveAttribute('aria-current', 'page');
    expect(screen.getByRole('banner')).toHaveTextContent('Recruiting');
  });

  it('shows the list, badges and states in Turkish', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: threePositions }).handlers);
    const { i18n, container } = renderApp(undefined, { route: '/positions' });
    await i18n.changeLanguage('tr');

    const table = await screen.findByRole('table', { name: 'Acme pozisyonları' });
    expect(rowsOf(table)[0]).toEqual(['POZ-2026-003', 'Designer', 'Product', 'Yok', 'Kapalı']);
    expect(within(table).getByText('Taslak')).toHaveClass('position-status-Draft');
    expect(within(table).getByText('Açık')).toHaveClass('position-status-Open');
    expect(screen.getByRole('heading', { name: 'Pozisyonlar', level: 2 })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni pozisyon' })).toBeInTheDocument();
    expect(within(screen.getByRole('navigation', { name: 'Ana menü' })).getByRole('link', { name: 'İşe Alım' })).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('shows the empty states in Turkish', async () => {
    server.use(sessionContinues(), meReturns(hilal), ...positionOrganization({ positions: [] }).handlers);
    const { i18n } = renderApp(undefined, { route: '/positions' });
    await i18n.changeLanguage('tr');

    expect(await screen.findByText('Sizi işe alım yöneticisi olarak belirten pozisyon yok.')).toBeInTheDocument();
  });
});
