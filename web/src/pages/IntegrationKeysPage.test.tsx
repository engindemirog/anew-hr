import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import { ada, anIntegrationKey, hilal, integrationKeysOrganization, meReturns, mert, problem, sam, sena, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function open(organization = integrationKeysOrganization(), language = 'en', user: CurrentUser = ada) {
  server.use(sessionContinues(), meReturns(user), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/integration-keys' });
  await rendered.i18n.changeLanguage(language);
  return { ...rendered, organization };
}

const table = () => screen.getByRole('table');
const rowOf = (name: string) => within(table()).getByText(name, { selector: 'td' }).closest('tr')!;

const KEYS = [
  anIntegrationKey({ id: 'k-active', name: 'Reporting warehouse', publicId: 'TESTKEY0AAAA', lastUsedAt: '2026-12-06T14:30:00Z' }),
  anIntegrationKey({
    id: 'k-expired',
    name: 'Old payroll bridge',
    publicId: 'TESTKEY0BBBB',
    permissions: ['ReadPositions'],
    status: 'Expired',
    createdAt: '2026-08-01T09:00:00Z',
    expiresAt: '2026-09-01T09:00:00Z',
  }),
  anIntegrationKey({
    id: 'k-revoked',
    name: 'Trial reader',
    publicId: 'TESTKEY0CCCC',
    status: 'Revoked',
    createdAt: '2026-11-01T09:00:00Z',
    revokedAt: '2026-11-20T09:00:00Z',
    revokedByName: 'Ali Admin',
  }),
];

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-07T12:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Integration keys screen (spec 0023, AC-1, AC-2, AC-7, AC-10)', () => {
  it.each([
    ['en', 'Integration keys', 'Loading integration keys…', 'Create key'],
    ['tr', 'Entegrasyon anahtarları', 'Entegrasyon anahtarları yükleniyor…', 'Anahtar oluştur'],
  ])('announces loading, then the intro card and Create key (%s)', async (language, heading, loading, create) => {
    const organization = integrationKeysOrganization();
    organization.respond('list', async () => {
      await delay(50);
      return HttpResponse.json({ keys: [], maxActive: 10 });
    });
    const { missingKeys } = await open(organization, language);

    expect(await screen.findByText(loading)).toBeInTheDocument();
    expect(screen.getByText(loading).closest('[role="status"]')).not.toBeNull();
    expect(await screen.findByRole('heading', { level: 2, name: heading })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: create })).not.toHaveAttribute('aria-disabled');
    expect(missingKeys).toEqual([]);
  });

  it.each([
    ['en', 'No integration keys yet.', 'A key never signs in as a person.'],
    ['tr', 'Henüz entegrasyon anahtarı yok.', 'Bir anahtar asla bir kişi olarak oturum açmaz.'],
  ])('shows no keys yet with the intro (%s)', async (language, empty, intro) => {
    const { missingKeys } = await open(integrationKeysOrganization(), language);

    expect(await screen.findByText(empty)).toBeInTheDocument();
    expect(screen.getByText(new RegExp(intro))).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });

  it('lists active, expired and revoked keys: the public id only, permissions, creator, last used or Never, a pill with its word, Revoke for active keys only', async () => {
    await open(integrationKeysOrganization(KEYS));

    expect(await screen.findByRole('table', { name: 'Integration keys of Acme' })).toBeInTheDocument();
    expect(within(table()).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Name', 'Key', 'Permissions', 'Created', 'Expires', 'Last used', 'Status', 'Actions']);
    expect(within(table()).getAllByRole('row').slice(1).map((r) => r.querySelector('td')?.textContent)).toEqual(['Reporting warehouse', 'Trial reader', 'Old payroll bridge']);

    const active = rowOf('Reporting warehouse');
    expect(within(active).getByLabelText('Key starting with TESTKEY0AAAA')).toHaveTextContent('TESTKEY0AAAA…');
    expect(within(active).getByText('Read positions')).toBeInTheDocument();
    expect(within(active).getByText('Read applications (masked)')).toBeInTheDocument();
    expect(within(active).getByText('by Ada Admin')).toBeInTheDocument();
    expect(within(active).getByText('Active')).toHaveClass('status-badge', 'integration-key-status-Active');
    expect(within(active).getByText(/Dec 6, 2026/)).toBeInTheDocument();
    // Fix round 1 (VERIFY Info-5): last used is a date line and a time line, each kept whole, never five broken lines.
    const lastUsed = active.querySelectorAll('td')[5];
    expect([...lastUsed.querySelectorAll('.integration-key-when')].map((line) => line.textContent)).toEqual(['Dec 6, 2026', new Intl.DateTimeFormat('en', { timeStyle: 'short' }).format(new Date('2026-12-06T14:30:00Z'))]);
    expect(within(active).getByRole('button', { name: 'Revoke Reporting warehouse' })).toHaveTextContent('Revoke');

    const expired = rowOf('Old payroll bridge');
    expect(within(expired).getByText('Expired')).toHaveClass('integration-key-status-Expired');
    expect(within(expired).getByText('Never')).toBeInTheDocument();
    expect(within(expired).queryByRole('button')).not.toBeInTheDocument();

    const revoked = rowOf('Trial reader');
    expect(within(revoked).getByText('Revoked')).toHaveClass('integration-key-status-Revoked');
    expect(within(revoked).getByText('by Ali Admin, Nov 20, 2026')).toBeInTheDocument();
    expect(within(revoked).queryByRole('button')).not.toBeInTheDocument();
  });

  it('shows the list in Turkish', async () => {
    const { missingKeys } = await open(integrationKeysOrganization(KEYS), 'tr');

    expect(await screen.findByRole('table', { name: 'Acme entegrasyon anahtarları' })).toBeInTheDocument();
    expect(within(table()).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Ad', 'Anahtar', 'İzinler', 'Oluşturuldu', 'Bitiş', 'Son kullanım', 'Durum', 'İşlemler']);
    expect(within(rowOf('Reporting warehouse')).getByText('Etkin')).toBeInTheDocument();
    expect(within(rowOf('Old payroll bridge')).getByText('Süresi doldu')).toBeInTheDocument();
    expect(within(rowOf('Old payroll bridge')).getByText('Hiç')).toBeInTheDocument();
    expect(within(rowOf('Trial reader')).getByText('İptal edildi')).toBeInTheDocument();
    expect(within(rowOf('Reporting warehouse')).getByRole('button', { name: 'Reporting warehouse anahtarını iptal et' })).toHaveTextContent('İptal et');
    expect(within(rowOf('Reporting warehouse')).getByText('Başvuruları okuma (maskeli)')).toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });

  it.each([
    ['en', 'At most 10 active keys. Revoke one to create another.', 'Create key'],
    ['tr', 'En fazla 10 etkin anahtar olabilir. Yenisini oluşturmak için birini iptal edin.', 'Anahtar oluştur'],
  ])('with ten active keys Create key is unavailable and says why (%s)', async (language, limit, create) => {
    const ten = Array.from({ length: 10 }, (_, i) => anIntegrationKey({ id: `k-${i}`, name: `System ${i}`, publicId: `TESTKEY0${String(i).padStart(4, '0')}` }));
    await open(integrationKeysOrganization(ten), language);
    const user = userEvent.setup();

    const button = await screen.findByRole('button', { name: create });
    expect(button).toHaveAttribute('aria-disabled', 'true');
    expect(button).toHaveAccessibleDescription(limit);
    await user.click(button);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('shows an error with a retry that loads the list', async () => {
    const organization = integrationKeysOrganization(KEYS);
    organization.respond('list', () => problem(500, 'server'));
    await open(organization);
    const user = userEvent.setup();

    expect(await screen.findByText('The integration keys could not be loaded.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('table')).toBeInTheDocument();
  });

  it.each([sena, mert, hilal, sam])('shows the no-permission message to $role, with no menu item', async (person) => {
    const organization = integrationKeysOrganization(KEYS);
    organization.respond('list', () => problem(403, 'access-denied'));
    await open(organization, 'en', person);

    expect(await screen.findByText('Only Administrators can manage integration keys.')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Integration keys' })).not.toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('gives Administrators the menu item right after Engine provider, current on this screen', async () => {
    await open(integrationKeysOrganization());
    const nav = await screen.findByRole('navigation', { name: 'Main' });

    const links = within(nav)
      .getAllByRole('link')
      .map((link) => link.textContent);
    expect(links.indexOf('Integration keys')).toBe(links.indexOf('Engine provider') + 1);
    await waitFor(() => expect(within(nav).getByRole('link', { name: 'Integration keys' })).toHaveAttribute('aria-current', 'page'));
  });
});
