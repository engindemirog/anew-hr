import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import { ada, aWebhookEndpoint, hilal, meReturns, mert, problem, sam, sena, sessionContinues, webhooksOrganization } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function open(organization = webhooksOrganization(), language = 'en', user: CurrentUser = ada) {
  server.use(sessionContinues(), meReturns(user), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/webhooks' });
  await rendered.i18n.changeLanguage(language);
  return { ...rendered, organization };
}

const table = () => screen.getByRole('table');
const rowOf = (name: string) => within(table()).getByText(name, { selector: 'td' }).closest('tr')!;

const ENDPOINTS = [
  aWebhookEndpoint({ id: 'h-active', name: 'Reporting warehouse', lastDeliveryAt: '2026-12-06T14:30:00Z', lastDeliveryStatus: 'Delivered' }),
  aWebhookEndpoint({
    id: 'h-disabled',
    name: 'Payroll bridge',
    address: 'https://payroll.example.test/hooks',
    events: ['ApplicationStageChanged'],
    status: 'Disabled',
    createdAt: '2026-11-15T09:00:00Z',
    statusChangedAt: '2026-11-20T09:00:00Z',
    statusChangedByName: 'Ali Admin',
  }),
  aWebhookEndpoint({
    id: 'h-deleted',
    name: 'Old reader',
    status: 'Deleted',
    createdAt: '2026-12-02T09:00:00Z',
    statusChangedAt: '2026-12-03T09:00:00Z',
    statusChangedByName: 'Ali Admin',
  }),
];

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-07T12:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Webhooks screen (spec 0024, AC-1, AC-8, AC-10)', () => {
  it.each([
    ['en', 'Webhooks', 'Loading webhook endpoints…', 'Add endpoint'],
    ['tr', "Webhook'lar", 'Webhook uç noktaları yükleniyor…', 'Uç nokta ekle'],
  ])('announces loading, then the intro card and Add endpoint (%s)', async (language, heading, loading, add) => {
    const organization = webhooksOrganization();
    organization.respond('list', async () => {
      await delay(50);
      return HttpResponse.json({ endpoints: [], maxEndpoints: 5 });
    });
    const { missingKeys } = await open(organization, language);

    expect(await screen.findByText(loading)).toBeInTheDocument();
    expect(screen.getByText(loading).closest('[role="status"]')).not.toBeNull();
    expect(await screen.findByRole('heading', { level: 2, name: heading })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: add })).not.toHaveAttribute('aria-disabled');
    expect(missingKeys).toEqual([]);
  });

  it.each([
    ['en', 'No webhook endpoints yet.', 'Addresses inside your network are not allowed.'],
    ['tr', 'Henüz webhook uç noktası yok.', 'Ağınızın içindeki adreslere izin verilmez.'],
  ])('shows no endpoints yet with the intro (%s)', async (language, empty, intro) => {
    const { missingKeys } = await open(webhooksOrganization(), language);

    expect(await screen.findByText(empty)).toBeInTheDocument();
    expect(screen.getByText(new RegExp(intro))).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });

  it('lists active, disabled and deleted endpoints: the address without its query, events, creator, last delivery or None, a pill with its word, the actions each allows', async () => {
    await open(webhooksOrganization(ENDPOINTS));

    expect(await screen.findByRole('table', { name: 'Webhook endpoints of Acme' })).toBeInTheDocument();
    expect(within(table()).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Name', 'Address', 'Events', 'Created', 'Last delivery', 'Status', 'Actions']);
    expect(within(table()).getAllByRole('row').slice(1).map((r) => r.querySelector('td')?.textContent)).toEqual(['Reporting warehouse', 'Payroll bridge', 'Old reader']);

    const active = rowOf('Reporting warehouse');
    expect(within(active).getByText('https://hooks.example.test/in?…')).toBeInTheDocument();
    expect(within(active).getByText('Application added')).toBeInTheDocument();
    expect(within(active).getByText('Stage changed')).toBeInTheDocument();
    expect(within(active).getByText('by Ada Admin')).toBeInTheDocument();
    expect(within(active).getByText('Dec 6, 2026')).toBeInTheDocument();
    expect(within(active).getByText('Delivered')).toHaveClass('status-badge', 'webhook-delivery-Delivered');
    expect(within(active).getByText('Active')).toHaveClass('status-badge', 'webhook-status-Active');
    expect(within(active).getByRole('link', { name: 'Deliveries of Reporting warehouse' })).toHaveAttribute('href', '/webhooks/h-active/deliveries');
    expect(within(active).getByRole('button', { name: 'Disable Reporting warehouse' })).toHaveTextContent('Disable');
    expect(within(active).getByRole('button', { name: 'Delete Reporting warehouse' })).toHaveTextContent('Delete');
    expect(within(active).queryByRole('button', { name: /^Enable/ })).not.toBeInTheDocument();

    const disabled = rowOf('Payroll bridge');
    expect(within(disabled).getByText('None')).toBeInTheDocument();
    expect(within(disabled).getByText('Disabled')).toHaveClass('webhook-status-Disabled');
    expect(within(disabled).getByText('by Ali Admin, Nov 20, 2026')).toBeInTheDocument();
    expect(within(disabled).getByRole('button', { name: 'Enable Payroll bridge' })).toBeInTheDocument();
    expect(within(disabled).queryByRole('button', { name: /^Disable/ })).not.toBeInTheDocument();

    const deleted = rowOf('Old reader');
    expect(within(deleted).getByText('Deleted')).toHaveClass('webhook-status-Deleted');
    expect(within(deleted).queryByRole('button')).not.toBeInTheDocument();
    expect(within(deleted).getByRole('link', { name: 'Deliveries of Old reader' })).toBeInTheDocument();
  });

  it('shows the list in Turkish', async () => {
    const { missingKeys } = await open(webhooksOrganization(ENDPOINTS), 'tr');

    expect(await screen.findByRole('table', { name: 'Acme webhook uç noktaları' })).toBeInTheDocument();
    expect(within(table()).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Ad', 'Adres', 'Olaylar', 'Oluşturuldu', 'Son gönderim', 'Durum', 'İşlemler']);
    expect(within(rowOf('Reporting warehouse')).getByText('Etkin')).toBeInTheDocument();
    expect(within(rowOf('Reporting warehouse')).getByText('Başvuru eklendi')).toBeInTheDocument();
    expect(within(rowOf('Payroll bridge')).getByText('Devre dışı')).toBeInTheDocument();
    expect(within(rowOf('Payroll bridge')).getByText('Yok')).toBeInTheDocument();
    expect(within(rowOf('Old reader')).getByText('Silindi')).toBeInTheDocument();
    expect(within(rowOf('Reporting warehouse')).getByRole('button', { name: 'Reporting warehouse uç noktasını devre dışı bırak' })).toHaveTextContent('Devre dışı bırak');
    expect(within(rowOf('Payroll bridge')).getByRole('button', { name: 'Payroll bridge uç noktasını etkinleştir' })).toHaveTextContent('Etkinleştir');
    expect(missingKeys).toEqual([]);
  });

  it.each([
    ['en', 'At most 5 endpoints. Delete one to add another.', 'Add endpoint'],
    ['tr', 'En fazla 5 uç nokta olabilir. Yenisini eklemek için birini silin.', 'Uç nokta ekle'],
  ])('with five endpoints not deleted Add endpoint is unavailable and says why, deleted ones not counted (%s)', async (language, limit, add) => {
    const five = Array.from({ length: 5 }, (_, i) => aWebhookEndpoint({ id: `h-${i}`, name: `System ${i}`, status: i === 4 ? 'Disabled' : 'Active' }));
    await open(webhooksOrganization([...five, aWebhookEndpoint({ id: 'gone', name: 'Gone', status: 'Deleted' })]), language);
    const user = userEvent.setup();

    const button = await screen.findByRole('button', { name: add });
    expect(button).toHaveAttribute('aria-disabled', 'true');
    expect(button).toHaveAccessibleDescription(limit);
    await user.click(button);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('shows an error with a retry that loads the list', async () => {
    const organization = webhooksOrganization(ENDPOINTS);
    organization.respond('list', () => problem(500, 'server'));
    await open(organization);
    const user = userEvent.setup();

    expect(await screen.findByText('The webhook endpoints could not be loaded.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('table')).toBeInTheDocument();
  });

  it.each([sena, mert, hilal, sam])('shows the no-permission message to $role, with no menu item', async (person) => {
    const organization = webhooksOrganization(ENDPOINTS);
    organization.respond('list', () => problem(403, 'access-denied'));
    await open(organization, 'en', person);

    expect(await screen.findByText('Only Administrators can manage webhooks.')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Webhooks' })).not.toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('gives Administrators the menu item right after Integration keys, current on this screen', async () => {
    await open(webhooksOrganization());
    const nav = await screen.findByRole('navigation', { name: 'Main' });

    const links = within(nav)
      .getAllByRole('link')
      .map((link) => link.textContent);
    expect(links.indexOf('Webhooks')).toBe(links.indexOf('Integration keys') + 1);
    await waitFor(() => expect(within(nav).getByRole('link', { name: 'Webhooks' })).toHaveAttribute('aria-current', 'page'));
  });
});
