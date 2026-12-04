import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { aPosition, meReturns, positionOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { POSITIONS_URL } from './positionBadges';

async function openDialog(action: string, positions = [aPosition()]) {
  const organization = positionOrganization({ positions });
  server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/positions/p-1' });
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: action });
  await user.click(opener);
  return { ...rendered, organization, user, opener, dialog: await screen.findByRole('dialog') };
}

describe('Position status dialogs (spec 0008, AC-6, AC-10)', () => {
  it('confirms opening, naming the position and the effect, then shows the new status and announces it', async () => {
    const { organization, user, dialog } = await openDialog('Open position', [aPosition({ version: 41 })]);

    expect(dialog).toHaveAccessibleName('Open POZ-2026-001?');
    expect(dialog).toHaveTextContent('“Backend Developer” becomes open for hiring. Its fields can no longer be edited.');
    const confirm = within(dialog).getByRole('button', { name: 'Open position' });
    await waitFor(() => expect(confirm).toHaveFocus());
    await user.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests).toEqual([{ method: 'POST', path: `${POSITIONS_URL}/p-1/open`, body: { version: 41 } }]);
    expect(await screen.findByText('POZ-2026-001 is open.')).toBeInTheDocument();
    expect(await within(screen.getByRole('region', { name: 'Position details' })).findByText('Open', { selector: '.status-badge' })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('heading', { level: 2 })).toHaveFocus());
  });

  it.each([
    ['Draft', 'Close position', 'Close POZ-2026-001?', 'The draft “Backend Developer” is closed without being opened. Its ID is never used again.', 'POZ-2026-001 is closed.', 'Closed'],
    ['Open', 'Close position', 'Close POZ-2026-001?', '“Backend Developer” is closed: hiring for it stops. You can reopen it later.', 'POZ-2026-001 is closed.', 'Closed'],
    ['Closed', 'Reopen position', 'Reopen POZ-2026-001?', '“Backend Developer” is open for hiring again.', 'POZ-2026-001 is open again.', 'Open'],
  ] as const)('confirms the change of a %s position with "%s"', async (status, action, title, body, done, after) => {
    const { user, dialog } = await openDialog(action, [aPosition({ status })]);

    expect(dialog).toHaveAccessibleName(title);
    expect(dialog).toHaveTextContent(body);
    await user.click(within(dialog).getByRole('button', { name: action }));

    expect(await screen.findByText(done)).toBeInTheDocument();
    expect(await within(screen.getByRole('region', { name: 'Position details' })).findByText(after, { selector: '.status-badge' })).toBeInTheDocument();
  });

  it('closes with Escape, changes nothing, and returns focus to the button that opened it', async () => {
    const { organization, user, opener } = await openDialog('Close position');

    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await waitFor(() => expect(opener).toHaveFocus());
    expect(organization.requests).toEqual([]);
  });

  it('keeps Tab inside the dialog', async () => {
    const { user, dialog } = await openDialog('Open position');

    await user.tab();
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toHaveFocus();
    await user.tab();
    expect(within(dialog).getByRole('button', { name: 'Open position' })).toHaveFocus();
  });

  it('shows the saving state', async () => {
    const { user, dialog } = await openDialog('Open position');
    server.use(
      http.post(`${POSITIONS_URL}/:id/:change`, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );

    await user.click(within(dialog).getByRole('button', { name: 'Open position' }));

    const saving = await within(dialog).findByRole('button', { name: 'Saving…' });
    expect(saving).toHaveAttribute('aria-busy', 'true');
  });

  it('refuses opening while the posting text is empty, with its reason', async () => {
    const { user, dialog, organization } = await openDialog('Open position', [aPosition({ postingText: '' })]);

    await user.click(within(dialog).getByRole('button', { name: 'Open position' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent('This draft has no posting text yet. Edit it and add one before opening it.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(organization.rows()[0].status).toBe('Draft');
  });

  it('refuses a change based on an outdated view, says so, and reloads the position on request', async () => {
    const { user, dialog, organization } = await openDialog('Close position');
    organization.rows()[0].title = 'Renamed meanwhile';
    server.use(http.post(`${POSITIONS_URL}/:id/:change`, () => problem(409, 'positions.changed')));

    await user.click(within(dialog).getByRole('button', { name: 'Close position' }));
    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent('Someone else changed this position meanwhile. Nothing was changed. Reload to see its current state.');

    await user.click(within(dialog).getByRole('button', { name: 'Reload' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Renamed meanwhile — POZ-2026-001', level: 2 })).toBeInTheDocument();
  });

  it('announces a server error inside the dialog', async () => {
    const { user, dialog } = await openDialog('Close position');
    server.use(http.post(`${POSITIONS_URL}/:id/:change`, () => HttpResponse.error()));

    await user.click(within(dialog).getByRole('button', { name: 'Close position' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The change could not be saved. Please try again.');
    expect(within(dialog).getByRole('button', { name: 'Close position' })).toBeEnabled();
  });

  it('shows the dialog in Turkish', async () => {
    const { i18n, dialog, container } = await openDialog('Open position');
    await i18n.changeLanguage('tr');

    await waitFor(() => expect(dialog).toHaveAccessibleName('POZ-2026-001 açılsın mı?'));
    expect(within(dialog).getByRole('button', { name: 'Pozisyonu aç' })).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
    expect(rawKeysIn(dialog)).toEqual([]);
  });
});
