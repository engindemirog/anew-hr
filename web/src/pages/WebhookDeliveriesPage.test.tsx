import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import { ada, aWebhookDelivery, aWebhookEndpoint, meReturns, problem, sena, sessionContinues, webhooksOrganization } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

const ENDPOINT = aWebhookEndpoint({ id: 'h-1', name: 'Reporting warehouse' });

const DELIVERIES = [
  aWebhookDelivery({
    id: 'd-pending',
    eventId: '0193a1b2-0000-7000-8000-000000000004',
    eventType: 'ApplicationStageChanged',
    occurredAt: '2026-12-07T11:00:00Z',
    status: 'Pending',
    attempts: 2,
    lastOutcome: 'HttpStatus',
    lastStatusCode: 503,
    lastAttemptAt: '2026-12-07T11:05:00Z',
    nextAttemptAt: '2026-12-07T11:35:00Z',
  }),
  aWebhookDelivery({ id: 'd-delivered', eventId: '0193a1b2-0000-7000-8000-000000000003', occurredAt: '2026-12-07T10:00:00Z' }),
  aWebhookDelivery({
    id: 'd-failed',
    eventId: '0193a1b2-0000-7000-8000-000000000002',
    occurredAt: '2026-12-06T10:00:00Z',
    status: 'Failed',
    attempts: 6,
    lastOutcome: 'TimedOut',
    lastStatusCode: null,
    lastAttemptAt: '2026-12-06T19:00:00Z',
  }),
  aWebhookDelivery({
    id: 'd-cancelled',
    eventId: '0193a1b2-0000-7000-8000-000000000001',
    occurredAt: '2026-12-05T10:00:00Z',
    status: 'Cancelled',
    attempts: 0,
    lastOutcome: null,
    lastStatusCode: null,
    lastAttemptAt: null,
  }),
];

async function open(organization = webhooksOrganization([ENDPOINT], { 'h-1': DELIVERIES }), language = 'en', user: CurrentUser = ada, id = 'h-1') {
  server.use(sessionContinues(), meReturns(user), ...organization.handlers);
  const rendered = renderApp(undefined, { route: `/webhooks/${id}/deliveries` });
  await rendered.i18n.changeLanguage(language);
  return { ...rendered, organization };
}

const at = (iso: string, language = 'en') => new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));
const rowOf = (eventId: string) => within(screen.getByRole('table')).getByText(eventId).closest('tr')!;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-07T12:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Delivery log (spec 0024, AC-7, AC-10)', () => {
  it('announces loading, then the endpoint and its deliveries with every status, the next attempt and the last outcome, and the note', async () => {
    const organization = webhooksOrganization([ENDPOINT], { 'h-1': DELIVERIES });
    organization.respond('deliveries', async () => {
      await delay(50);
      return HttpResponse.json({ endpoint: { id: 'h-1', name: 'Reporting warehouse', address: 'https://hooks.example.test/in?…', status: 'Active' }, deliveries: DELIVERIES, shown: 4 });
    });
    const { missingKeys } = await open(organization);

    expect(await screen.findByText('Loading the delivery log…')).toBeInTheDocument();
    expect(await screen.findByRole('heading', { level: 2, name: 'Delivery log' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to Webhooks' })).toHaveAttribute('href', '/webhooks');
    expect(await screen.findByRole('heading', { level: 3, name: 'Reporting warehouse' })).toBeInTheDocument();
    expect(screen.getByText('https://hooks.example.test/in?…')).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'Newest 4 deliveries of Reporting warehouse' });
    expect(within(table).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Event', 'Happened', 'Status', 'Attempts', 'Last outcome']);

    const pending = rowOf('0193a1b2-0000-7000-8000-000000000004');
    expect(within(pending).getByText('Stage changed')).toBeInTheDocument();
    expect(within(pending).getByText('Pending')).toHaveClass('status-badge', 'webhook-delivery-Pending');
    expect(within(pending).getByText(`Next attempt ${at('2026-12-07T11:35:00Z')}`)).toBeInTheDocument();
    expect(within(pending).getByText('HTTP 503')).toBeInTheDocument();
    expect(within(pending).getByText(at('2026-12-07T11:05:00Z'))).toBeInTheDocument();
    expect(within(pending).getByText('2')).toBeInTheDocument();

    expect(within(rowOf('0193a1b2-0000-7000-8000-000000000003')).getByText('Delivered', { selector: '.status-badge' })).toHaveClass('webhook-delivery-Delivered');
    expect(within(rowOf('0193a1b2-0000-7000-8000-000000000003')).getByText('HTTP 204')).toBeInTheDocument();
    const failed = rowOf('0193a1b2-0000-7000-8000-000000000002');
    expect(within(failed).getByText('Failed')).toHaveClass('webhook-delivery-Failed');
    expect(within(failed).getByText('Timed out')).toBeInTheDocument();
    const cancelled = rowOf('0193a1b2-0000-7000-8000-000000000001');
    expect(within(cancelled).getByText('Cancelled')).toHaveClass('webhook-delivery-Cancelled');
    expect(within(cancelled).getByText('None')).toBeInTheDocument();
    expect(screen.getByText('Message contents are not kept here.')).toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });

  it('shows the log in Turkish', async () => {
    const { missingKeys } = await open(undefined, 'tr');

    expect(await screen.findByRole('table', { name: 'Reporting warehouse için en yeni 4 gönderim' })).toBeInTheDocument();
    expect(within(screen.getByRole('table')).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Olay', 'Gerçekleşti', 'Durum', 'Deneme', 'Son sonuç']);
    expect(within(rowOf('0193a1b2-0000-7000-8000-000000000004')).getByText('Bekliyor')).toBeInTheDocument();
    expect(within(rowOf('0193a1b2-0000-7000-8000-000000000004')).getByText(`Sonraki deneme ${at('2026-12-07T11:35:00Z', 'tr')}`)).toBeInTheDocument();
    expect(within(rowOf('0193a1b2-0000-7000-8000-000000000002')).getByText('Zaman aşımı')).toBeInTheDocument();
    expect(within(rowOf('0193a1b2-0000-7000-8000-000000000001')).getByText('İptal edildi')).toBeInTheDocument();
    expect(screen.getByText('Mesaj içerikleri burada tutulmaz.')).toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });

  it.each([
    ['ConnectionFailed', 'Connection failed'],
    ['TlsFailed', 'TLS failed'],
    ['AddressNotAllowed', 'Address not allowed'],
    ['SecretUnreadable', 'Not sent'],
  ] as const)('names the outcome %s without a status code', async (lastOutcome, text) => {
    await open(webhooksOrganization([ENDPOINT], { 'h-1': [aWebhookDelivery({ status: 'Pending', lastOutcome, lastStatusCode: null })] }));

    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it('counts the deliveries it shows in its caption, one in the singular (VERIFY round 1, F-6)', async () => {
    const organization = webhooksOrganization([ENDPOINT], { 'h-1': DELIVERIES });
    organization.respond('deliveries', () =>
      HttpResponse.json({ endpoint: { id: 'h-1', name: 'Reporting warehouse', address: 'https://hooks.example.test/in?…', status: 'Active' }, deliveries: DELIVERIES.slice(0, 1), shown: 1 }),
    );
    await open(organization);

    expect(await screen.findByRole('table', { name: 'Newest 1 delivery of Reporting warehouse' })).toBeInTheDocument();
  });

  it('names a redirect not followed by its status code', async () => {
    await open(webhooksOrganization([ENDPOINT], { 'h-1': [aWebhookDelivery({ status: 'Pending', lastOutcome: 'RedirectNotFollowed', lastStatusCode: 302 })] }));

    expect(await screen.findByText('HTTP 302')).toBeInTheDocument();
  });

  it('says no deliveries yet', async () => {
    await open(webhooksOrganization([ENDPOINT]));

    expect(await screen.findByText('No deliveries yet.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('says not found for an unknown or another organization’s endpoint', async () => {
    await open(webhooksOrganization([ENDPOINT]), 'en', ada, 'other');

    expect(await screen.findByText('This webhook endpoint was not found.')).toBeInTheDocument();
  });

  it('shows the no-permission message to every other role', async () => {
    const organization = webhooksOrganization([ENDPOINT]);
    organization.respond('deliveries', () => problem(403, 'access-denied'));
    await open(organization, 'en', sena);

    expect(await screen.findByText('Only Administrators can manage webhooks.')).toBeInTheDocument();
  });

  it('shows an error with a retry that loads the log', async () => {
    const organization = webhooksOrganization([ENDPOINT], { 'h-1': DELIVERIES });
    organization.respond('deliveries', () => problem(500, 'server'));
    await open(organization);
    const user = userEvent.setup();

    expect(await screen.findByText('The delivery log could not be loaded.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('table')).toBeInTheDocument();
  });
});
