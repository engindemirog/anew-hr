import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ada, anIntegrationKey, integrationKeysOrganization, meReturns, problem, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function openRevoke(organization = integrationKeysOrganization([anIntegrationKey()]), language = 'en') {
  server.use(sessionContinues(), meReturns(ada), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/integration-keys' });
  await rendered.i18n.changeLanguage(language);
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: language === 'tr' ? 'Reporting warehouse anahtarını iptal et' : 'Revoke Reporting warehouse' });
  await user.click(opener);
  const dialog = screen.getByRole('dialog', { name: language === 'tr' ? 'Entegrasyon anahtarını iptal et' : 'Revoke integration key' });
  return { ...rendered, organization, user, opener, dialog };
}

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-07T12:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Revoke integration key (spec 0023, AC-2, AC-10)', () => {
  it.each([
    ['en', 'Revoke Reporting warehouse? Systems using this key lose access at once. This cannot be undone.', 'Revoke', 'Cancel'],
    ['tr', 'Reporting warehouse iptal edilsin mi? Bu anahtarı kullanan sistemler erişimini hemen kaybeder. Bu işlem geri alınamaz.', 'İptal et', 'Vazgeç'],
  ])('asks to confirm by name, with Revoke focused and no code asked (%s)', async (language, body, confirm, cancel) => {
    const { dialog, missingKeys } = await openRevoke(undefined, language);

    expect(within(dialog).getByText(body)).toBeInTheDocument();
    await waitFor(() => expect(within(dialog).getByRole('button', { name: confirm })).toHaveFocus());
    expect(within(dialog).getByRole('button', { name: cancel })).toBeEnabled();
    expect(within(dialog).queryByRole('textbox')).not.toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });

  it('revokes: the list shows the key revoked, without Revoke, and the change is announced', async () => {
    const { user, dialog, organization } = await openRevoke();

    await user.click(within(dialog).getByRole('button', { name: 'Revoke' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests.map((r) => r.url)).toEqual(['/api/v1/integration-keys/key-1/revoke']);
    const row = (await screen.findByText('Revoked', { selector: '.status-badge' })).closest('tr')!;
    expect(within(row).getByText('by Ada Admin, Dec 7, 2026')).toBeInTheDocument();
    expect(within(row).queryByRole('button')).not.toBeInTheDocument();
    expect(screen.getByText('Reporting warehouse was revoked.').closest('[role="status"]')).not.toBeNull();
    // Fix round 1 (VERIFY F-4): the row's Revoke left with the row; focus goes to the page heading, not the body.
    await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: 'Integration keys' })).toHaveFocus());
    expect(document.body).not.toHaveFocus();
  });

  it('while revoking, shows Revoking…, disables both buttons, ignores Escape and a second press', async () => {
    const organization = integrationKeysOrganization([anIntegrationKey()]);
    organization.respond('revoke', async () => {
      await delay(100);
      return HttpResponse.json({ id: 'key-1', revokedAt: '2026-12-07T11:00:00Z' });
    });
    const { user, dialog } = await openRevoke(organization);

    await user.dblClick(within(dialog).getByRole('button', { name: 'Revoke' }));
    expect(within(dialog).getByRole('button', { name: 'Revoking…' })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled();
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests).toHaveLength(1);
  });

  it('when the key was already revoked meanwhile, closes, says so and reloads the list', async () => {
    const organization = integrationKeysOrganization([anIntegrationKey()]);
    const { user, dialog } = await openRevoke(organization);
    organization.respond('revoke', () => problem(409, 'integration-keys.already-revoked'));
    organization.respond('list', () => HttpResponse.json({ keys: [anIntegrationKey({ status: 'Revoked', revokedAt: '2026-12-07T10:00:00Z', revokedByName: 'Ali Admin' })], maxActive: 10 }));

    await user.click(within(dialog).getByRole('button', { name: 'Revoke' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByText('This key had already been revoked. The list is up to date.').closest('[role="status"]')).not.toBeNull();
    expect(await screen.findByText('by Ali Admin, Dec 7, 2026')).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: 'Integration keys' })).toHaveFocus());
  });

  it('announces a server error and keeps the dialog', async () => {
    const organization = integrationKeysOrganization([anIntegrationKey()]);
    organization.respond('revoke', () => problem(500, 'server'));
    const { user, dialog } = await openRevoke(organization);

    await user.click(within(dialog).getByRole('button', { name: 'Revoke' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent('The key could not be revoked. Please try again.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(dialog).getByRole('button', { name: 'Revoke' })).toBeEnabled();
  });

  it('cancels and returns focus to the row’s Revoke', async () => {
    const { user, dialog, opener } = await openRevoke();

    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(opener).toHaveFocus();
  });
});
