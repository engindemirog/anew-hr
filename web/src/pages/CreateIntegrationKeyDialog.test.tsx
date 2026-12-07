import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ada, anIntegrationKey, FAKE_KEY, integrationKeysOrganization, meReturns, problem, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function openCreate(organization = integrationKeysOrganization(), language = 'en') {
  server.use(sessionContinues(), meReturns(ada), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/integration-keys' });
  await rendered.i18n.changeLanguage(language);
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: language === 'tr' ? 'Anahtar oluştur' : 'Create key' });
  await user.click(opener);
  const dialog = screen.getByRole('dialog', { name: language === 'tr' ? 'Entegrasyon anahtarı oluştur' : 'Create integration key' });
  return { ...rendered, organization, user, opener, dialog };
}

/** Fills the form as a person does; the code is typed only when given. */
async function fill(user: ReturnType<typeof userEvent.setup>, dialog: HTMLElement, { name = 'Reporting warehouse', permissions = ['Read positions'], code = '123456' } = {}) {
  if (name) await user.type(within(dialog).getByLabelText('Name'), name);
  for (const permission of permissions) await user.click(within(dialog).getByRole('checkbox', { name: permission }));
  if (code) await user.type(within(dialog).getByLabelText('Authenticator code'), code);
}

describe('Create integration key (spec 0023, AC-1, AC-9, AC-10)', () => {
  it.each([
    ['en', 'Name', 'Permissions', 'Read positions', 'Read applications (masked)', 'Expires after', '90 days', 'Authenticator code', 'The key is shown once.', 'Create'],
    ['tr', 'Ad', 'İzinler', 'Pozisyonları okuma', 'Başvuruları okuma (maskeli)', 'Geçerlilik süresi', '90 gün', 'Doğrulama kodu', 'Anahtar yalnızca bir kez gösterilir.', 'Oluştur'],
  ])(
    'shows the form: name focused, permissions and expiry as fieldsets with legends, 90 days chosen, the code field and the notice (%s)',
    async (language, name, permissions, positions, applications, expires, ninety, code, notice, create) => {
      const { dialog, missingKeys } = await openCreate(undefined, language);

      await waitFor(() => expect(within(dialog).getByLabelText(name)).toHaveFocus());
      const permissionGroup = within(dialog).getByRole('group', { name: permissions });
      expect(within(permissionGroup).getByRole('checkbox', { name: positions })).not.toBeChecked();
      expect(within(permissionGroup).getByRole('checkbox', { name: applications })).not.toBeChecked();
      const expiryGroup = within(dialog).getByRole('group', { name: expires });
      expect(within(expiryGroup).getAllByRole('radio')).toHaveLength(4);
      expect(within(expiryGroup).getByRole('radio', { name: ninety })).toBeChecked();
      expect(within(dialog).getByLabelText(code)).toHaveAttribute('autocomplete', 'one-time-code');
      expect(within(dialog).getByText(new RegExp(notice))).toBeInTheDocument();
      expect(within(dialog).getByRole('button', { name: create })).toBeEnabled();
      expect(missingKeys).toEqual([]);
    },
  );

  it('creates a key: sends the form, shows the key once with copy and copied announced, and on Done focus returns to Create key and the list shows it', async () => {
    const { user, dialog, opener, organization } = await openCreate();

    await user.type(within(dialog).getByLabelText('Name'), '  Reporting warehouse  ');
    await user.click(within(dialog).getByRole('checkbox', { name: 'Read applications (masked)' }));
    await user.click(within(dialog).getByRole('radio', { name: '180 days' }));
    await user.type(within(dialog).getByLabelText('Authenticator code'), '123456');
    await user.click(within(dialog).getByRole('button', { name: 'Create' }));

    const field = await screen.findByLabelText('Integration key');
    const secret = screen.getByRole('dialog', { name: 'Create integration key' });
    expect(organization.requests[0].body).toEqual({ name: '  Reporting warehouse  ', permissions: ['ReadApplications'], expiresInDays: 180, code: '123456' });
    expect(field).toHaveValue(FAKE_KEY);
    expect(field).toHaveAttribute('readonly');
    expect(field).toHaveAccessibleDescription('Copy it now: it will not be shown again.');
    await waitFor(() => expect(within(secret).getByRole('button', { name: 'Copy' })).toHaveFocus());
    await user.keyboard('{Enter}');
    expect(await navigator.clipboard.readText()).toBe(FAKE_KEY);
    expect(within(secret).getByRole('status')).toHaveTextContent('Copied');
    expect(within(secret).getByRole('button', { name: 'Copied' })).toBeInTheDocument();

    await user.click(within(secret).getByRole('button', { name: 'Done' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.queryByDisplayValue(FAKE_KEY)).not.toBeInTheDocument();
    expect(document.body).not.toHaveTextContent(FAKE_KEY);
    expect(opener).toHaveFocus();
    expect(await screen.findByText('Reporting warehouse', { selector: 'td' })).toBeInTheDocument();
    expect(screen.getByText('Reporting warehouse was created.')).toBeInTheDocument();
  });

  it.each([
    ['', 'Enter a name.'],
    ['x'.repeat(101), 'The name is too long: at most 100 characters.'],
    ['Reporting warehouse', 'An active key already has this name.'],
  ])('refuses the name at its field and focuses it: %j', async (name, text) => {
    const { user, dialog } = await openCreate(integrationKeysOrganization([anIntegrationKey({ name: 'REPORTING WAREHOUSE' })]));

    await fill(user, dialog, { name });
    await user.click(within(dialog).getByRole('button', { name: 'Create' }));

    const input = within(dialog).getByLabelText('Name');
    await waitFor(() => expect(input).toHaveFocus());
    expect(input).toHaveAttribute('aria-invalid', 'true');
    expect(input).toHaveAccessibleDescription(text);
  });

  it('refuses no permission chosen at the fieldset and focuses its first box', async () => {
    const { user, dialog } = await openCreate();

    await fill(user, dialog, { permissions: [] });
    await user.click(within(dialog).getByRole('button', { name: 'Create' }));

    const group = within(dialog).getByRole('group', { name: 'Permissions' });
    await waitFor(() => expect(within(group).getByRole('checkbox', { name: 'Read positions' })).toHaveFocus());
    expect(group).toHaveAccessibleDescription('Choose at least one permission.');
    expect(within(group).getByRole('checkbox', { name: 'Read positions' })).toHaveAttribute('aria-invalid', 'true');
  });

  it.each([
    ['', 'Enter the code from your authenticator app.'],
    ['000000', 'That code is not correct. Check the app and try again.'],
    ['999999', 'Too many failed attempts. Please try again later.'],
  ])('announces a missing, wrong or locked code (%j) and clears the field', async (code, text) => {
    const { user, dialog } = await openCreate();

    await fill(user, dialog, { code });
    await user.click(within(dialog).getByRole('button', { name: 'Create' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(dialog).getByLabelText('Authenticator code')).toHaveValue('');
    // A wrong or missing code marks the field; a lock is about the person, not the code typed.
    if (code === '999999') expect(within(dialog).getByLabelText('Authenticator code')).not.toHaveAttribute('aria-invalid');
    else expect(within(dialog).getByLabelText('Authenticator code')).toHaveAttribute('aria-invalid', 'true');
  });

  it('in Turkish, says a wrong code and a lock in Turkish', async () => {
    const { user, dialog, missingKeys } = await openCreate(undefined, 'tr');

    await user.type(within(dialog).getByLabelText('Ad'), 'Rapor deposu');
    await user.click(within(dialog).getByRole('checkbox', { name: 'Pozisyonları okuma' }));
    await user.type(within(dialog).getByLabelText('Doğrulama kodu'), '000000');
    await user.click(within(dialog).getByRole('button', { name: 'Oluştur' }));
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Bu kod doğru değil. Uygulamayı kontrol edip tekrar deneyin.');

    await user.type(within(dialog).getByLabelText('Doğrulama kodu'), '999999');
    await user.click(within(dialog).getByRole('button', { name: 'Oluştur' }));
    await waitFor(() => expect(within(dialog).getByRole('alert')).toHaveTextContent('Çok fazla başarısız deneme. Lütfen daha sonra tekrar deneyin.'));
    expect(missingKeys).toEqual([]);
  });

  it('while creating, disables both buttons, shows Creating…, keeps Escape from closing and ignores a second press', async () => {
    const organization = integrationKeysOrganization();
    organization.respond('create', async () => {
      await delay(100);
      return HttpResponse.json({ id: 'new-1', key: FAKE_KEY });
    });
    const { user, dialog } = await openCreate(organization);

    await fill(user, dialog);
    await user.dblClick(within(dialog).getByRole('button', { name: 'Create' }));

    expect(within(dialog).getByRole('button', { name: 'Creating…' })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled();
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(await screen.findByLabelText('Integration key')).toHaveValue(FAKE_KEY);
    expect(organization.requests).toHaveLength(1);
  });

  it('says the limit was reached meanwhile and reloads the list', async () => {
    const organization = integrationKeysOrganization();
    const { user, dialog } = await openCreate(organization);
    organization.respond('create', () => problem(409, 'integration-keys.limit'));
    organization.respond('list', () => HttpResponse.json({ keys: [anIntegrationKey({ name: 'Added elsewhere' })], maxActive: 10 }));

    await fill(user, dialog);
    await user.click(within(dialog).getByRole('button', { name: 'Create' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('At most 10 active keys. Revoke one to create another.');
    expect(await screen.findByText('Added elsewhere', { selector: 'td' })).toBeInTheDocument();
  });

  it('announces a server error and keeps the form', async () => {
    const organization = integrationKeysOrganization();
    organization.respond('create', () => problem(500, 'server'));
    const { user, dialog } = await openCreate(organization);

    await fill(user, dialog);
    await user.click(within(dialog).getByRole('button', { name: 'Create' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The key could not be created. Please try again.');
    expect(within(dialog).getByLabelText('Name')).toHaveValue('Reporting warehouse');
    expect(within(dialog).getByRole('button', { name: 'Create' })).toBeEnabled();
  });

  it('cancels with Escape and returns focus to Create key', async () => {
    const { user, opener } = await openCreate();

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(opener).toHaveFocus();
  });
});
