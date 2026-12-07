import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ada, aWebhookEndpoint, meReturns, problem, sessionContinues, webhooksOrganization } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

const ACTIVE = aWebhookEndpoint({ id: 'h-active', name: 'Reporting warehouse' });
const DISABLED = aWebhookEndpoint({ id: 'h-disabled', name: 'Payroll bridge', status: 'Disabled', createdAt: '2026-11-01T09:00:00Z' });

async function openDialog(button: string, organization = webhooksOrganization([ACTIVE, DISABLED]), language = 'en') {
  server.use(sessionContinues(), meReturns(ada), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/webhooks' });
  await rendered.i18n.changeLanguage(language);
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: button });
  await user.click(opener);
  return { ...rendered, organization, user, opener, dialog: screen.getByRole('dialog') };
}

describe('Disable, enable and delete a webhook endpoint (spec 0024, AC-8, AC-10)', () => {
  it('disables after a confirmation naming the endpoint, announces it and focuses the heading', async () => {
    const { user, dialog, organization } = await openDialog('Disable Reporting warehouse');

    expect(dialog).toHaveAccessibleName('Disable webhook endpoint');
    expect(within(dialog).getByText('Disable Reporting warehouse? No new events are sent to it, and waiting deliveries are cancelled.')).toBeInTheDocument();
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Disable' })).toHaveFocus());
    await user.click(within(dialog).getByRole('button', { name: 'Disable' }));

    expect(await screen.findByText('Reporting warehouse was disabled.')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: 'Webhooks' })).toHaveFocus());
    expect(organization.requests).toEqual([{ method: 'POST', url: '/api/v1/webhooks/h-active/disable', body: null }]);
    expect(await screen.findByRole('button', { name: 'Enable Reporting warehouse' })).toBeInTheDocument();
  });

  it('deletes after a confirmation that it cannot be undone, with a danger button', async () => {
    const { user, dialog } = await openDialog('Delete Payroll bridge');

    expect(dialog).toHaveAccessibleName('Delete webhook endpoint');
    expect(within(dialog).getByText('Delete Payroll bridge? Its signing secret is destroyed and waiting deliveries are cancelled. This cannot be undone.')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Delete' })).toHaveClass('button-danger-solid');
    await user.click(within(dialog).getByRole('button', { name: 'Delete' }));

    expect(await screen.findByText('Payroll bridge was deleted.')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Delete Payroll bridge' })).not.toBeInTheDocument());
  });

  it('enables with a fresh code', async () => {
    const { user, dialog, organization } = await openDialog('Enable Payroll bridge');

    expect(dialog).toHaveAccessibleName('Enable webhook endpoint');
    expect(within(dialog).getByText('Enable Payroll bridge? Events from now on are sent to it; missed events are not.')).toBeInTheDocument();
    expect(within(dialog).getByLabelText('Authenticator code')).toHaveAccessibleDescription('The current code from your authenticator app.');
    await user.type(within(dialog).getByLabelText('Authenticator code'), '123456');
    await user.click(within(dialog).getByRole('button', { name: 'Enable' }));

    expect(await screen.findByText('Payroll bridge was enabled.')).toBeInTheDocument();
    expect(organization.requests).toEqual([{ method: 'POST', url: '/api/v1/webhooks/h-disabled/enable', body: { code: '123456' } }]);
  });

  it.each([
    ['', 'Enter the code from your authenticator app.'],
    ['000000', 'That code is not correct. Check the app and try again.'],
    ['999999', 'Too many failed attempts. Please try again later.'],
  ])('enable announces a missing, wrong or locked code (%j), clears the field and stays open', async (code, text) => {
    const { user, dialog } = await openDialog('Enable Payroll bridge');

    if (code) await user.type(within(dialog).getByLabelText('Authenticator code'), code);
    await user.click(within(dialog).getByRole('button', { name: 'Enable' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(dialog).getByLabelText('Authenticator code')).toHaveValue('');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it.each([
    ['Disable', 'Reporting warehouse', 'disable', 'webhooks.already-changed'],
    ['Delete', 'Reporting warehouse', 'delete', 'webhooks.deleted'],
  ] as const)('%s changed meanwhile closes, says so and reloads the list', async (action, name, kind, code) => {
    const organization = webhooksOrganization([ACTIVE, DISABLED]);
    const { user, dialog } = await openDialog(`${action} ${name}`, organization);
    organization.respond(kind, () => problem(409, code));
    organization.respond('list', () => HttpResponse.json({ endpoints: [{ ...ACTIVE, status: 'Deleted' }, DISABLED], maxEndpoints: 5 }));

    await user.click(within(dialog).getByRole('button', { name: action }));

    expect(await screen.findByText('This endpoint had already been changed. The list is up to date.')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('button', { name: `Disable ${name}` })).not.toBeInTheDocument());
  });

  it.each([
    ['Disable', 'Reporting warehouse', 'disable', 'The endpoint could not be disabled. Please try again.'],
    ['Delete', 'Reporting warehouse', 'delete', 'The endpoint could not be deleted. Please try again.'],
    ['Enable', 'Payroll bridge', 'enable', 'The endpoint could not be enabled. Please try again.'],
  ] as const)('%s announces a server error and stays open', async (action, name, kind, text) => {
    const organization = webhooksOrganization([ACTIVE, DISABLED]);
    const { user, dialog } = await openDialog(`${action} ${name}`, organization);
    organization.respond(kind, () => problem(500, 'server'));

    if (kind === 'enable') await user.type(within(dialog).getByLabelText('Authenticator code'), '123456');
    await user.click(within(dialog).getByRole('button', { name: action }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(text);
    expect(within(dialog).getByRole('button', { name: action })).toBeEnabled();
  });

  it('while working, disables both buttons, keeps Escape from closing and ignores a second press', async () => {
    const organization = webhooksOrganization([ACTIVE, DISABLED]);
    organization.respond('disable', async () => {
      await delay(100);
      return HttpResponse.json({ id: ACTIVE.id, status: 'Disabled', at: '2026-12-07T11:00:00Z' });
    });
    const { user, dialog } = await openDialog('Disable Reporting warehouse', organization);

    await user.dblClick(within(dialog).getByRole('button', { name: 'Disable' }));

    expect(within(dialog).getByRole('button', { name: 'Disabling…' })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled();
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(await screen.findByText('Reporting warehouse was disabled.')).toBeInTheDocument();
    expect(organization.requests.filter((r) => r.url.endsWith('/disable'))).toHaveLength(1);
  });

  it('cancels with Escape and returns focus to the button that opened it', async () => {
    const { user, opener } = await openDialog('Delete Reporting warehouse');

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(opener).toHaveFocus();
  });

  it('shows the three dialogs in Turkish', async () => {
    const { user, dialog, missingKeys } = await openDialog('Reporting warehouse uç noktasını devre dışı bırak', undefined, 'tr');

    expect(dialog).toHaveAccessibleName('Webhook uç noktasını devre dışı bırak');
    expect(within(dialog).getByText('Reporting warehouse devre dışı bırakılsın mı? Ona yeni olay gönderilmez ve bekleyen gönderimler iptal edilir.')).toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Vazgeç' }));
    await user.click(screen.getByRole('button', { name: 'Payroll bridge uç noktasını etkinleştir' }));
    expect(within(screen.getByRole('dialog')).getByText('Payroll bridge etkinleştirilsin mi? Bundan sonraki olaylar ona gönderilir; kaçırılanlar gönderilmez.')).toBeInTheDocument();
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Vazgeç' }));
    await user.click(screen.getByRole('button', { name: 'Payroll bridge uç noktasını sil' }));
    expect(within(screen.getByRole('dialog')).getByText('Payroll bridge silinsin mi? İmzalama anahtarı yok edilir ve bekleyen gönderimler iptal edilir. Bu işlem geri alınamaz.')).toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });
});
