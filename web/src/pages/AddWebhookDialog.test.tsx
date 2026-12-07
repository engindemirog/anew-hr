import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ada, aWebhookEndpoint, FAKE_WEBHOOK_SECRET, meReturns, problem, sessionContinues, webhooksOrganization } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

async function openAdd(organization = webhooksOrganization(), language = 'en') {
  server.use(sessionContinues(), meReturns(ada), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/webhooks' });
  await rendered.i18n.changeLanguage(language);
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: language === 'tr' ? 'Uç nokta ekle' : 'Add endpoint' });
  await user.click(opener);
  const dialog = screen.getByRole('dialog', { name: language === 'tr' ? 'Webhook uç noktası ekle' : 'Add webhook endpoint' });
  return { ...rendered, organization, user, opener, dialog };
}

/** Fills the form as a person does; a field is typed only when given. */
async function fill(
  user: ReturnType<typeof userEvent.setup>,
  dialog: HTMLElement,
  { name = 'Reporting warehouse', url = 'https://hooks.example.test/in?token=t', events = ['Application added'], code = '123456' } = {},
) {
  if (name) await user.type(within(dialog).getByLabelText('Name'), name);
  if (url) await user.type(within(dialog).getByLabelText('Address (https)'), url);
  for (const event of events) await user.click(within(dialog).getByRole('checkbox', { name: event }));
  if (code) await user.type(within(dialog).getByLabelText('Authenticator code'), code);
}

describe('Add webhook endpoint (spec 0024, AC-1, AC-2, AC-9, AC-10)', () => {
  it.each([
    ['en', 'Name', 'Address (https)', 'It must start with https://.', 'Events', 'Application added', 'Stage changed', 'Authenticator code', 'Events leave this product', 'Add'],
    ['tr', 'Ad', 'Adres (https)', 'https:// ile başlamalıdır.', 'Olaylar', 'Başvuru eklendi', 'Aşama değişti', 'Doğrulama kodu', 'Olaylar bu üründen', 'Ekle'],
  ])(
    'shows the form: name focused, the address hint, events as a fieldset with a legend, the code field and the notice (%s)',
    async (language, name, address, hint, events, created, stage, code, notice, add) => {
      const { dialog, missingKeys } = await openAdd(undefined, language);

      await waitFor(() => expect(within(dialog).getByLabelText(name)).toHaveFocus());
      expect(within(dialog).getByLabelText(address)).toHaveAccessibleDescription(hint);
      const group = within(dialog).getByRole('group', { name: events });
      expect(within(group).getByRole('checkbox', { name: created })).not.toBeChecked();
      expect(within(group).getByRole('checkbox', { name: stage })).not.toBeChecked();
      expect(within(dialog).getByLabelText(code)).toHaveAttribute('autocomplete', 'one-time-code');
      expect(within(dialog).getByText(new RegExp(notice))).toBeInTheDocument();
      expect(within(dialog).getByRole('button', { name: add })).toBeEnabled();
      expect(missingKeys).toEqual([]);
    },
  );

  it('adds an endpoint: sends the form, shows the secret once with copy and copied announced, and on Done focus returns to Add endpoint and the list shows it', async () => {
    const { user, dialog, opener, organization } = await openAdd();

    await fill(user, dialog, { events: ['Application added', 'Stage changed'] });
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    const field = await screen.findByLabelText('Signing secret');
    const secret = screen.getByRole('dialog', { name: 'Add webhook endpoint' });
    expect(organization.requests[0].body).toEqual({
      name: 'Reporting warehouse',
      url: 'https://hooks.example.test/in?token=t',
      events: ['ApplicationCreated', 'ApplicationStageChanged'],
      code: '123456',
    });
    expect(field).toHaveValue(FAKE_WEBHOOK_SECRET);
    expect(field).toHaveAttribute('readonly');
    expect(field).toHaveAccessibleDescription("Copy it now: it will not be shown again. The receiver uses it to check each message's signature.");
    await waitFor(() => expect(within(secret).getByRole('button', { name: 'Copy' })).toHaveFocus());
    await user.keyboard('{Enter}');
    expect(await navigator.clipboard.readText()).toBe(FAKE_WEBHOOK_SECRET);
    expect(within(secret).getByRole('status')).toHaveTextContent('Copied');

    await user.click(within(secret).getByRole('button', { name: 'Done' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(document.body).not.toHaveTextContent(FAKE_WEBHOOK_SECRET);
    expect(opener).toHaveFocus();
    expect(await screen.findByText('Reporting warehouse', { selector: 'td' })).toBeInTheDocument();
    expect(screen.getByText('https://hooks.example.test/in?…')).toBeInTheDocument();
    expect(screen.getByText('Reporting warehouse was added.')).toBeInTheDocument();
  });

  it.each([
    ['', 'Enter a name.'],
    ['x'.repeat(101), 'The name is too long: at most 100 characters.'],
    ['Reporting warehouse', 'Another endpoint already has this name.'],
  ])('refuses the name at its field and focuses it: %j', async (name, text) => {
    const { user, dialog } = await openAdd(webhooksOrganization([aWebhookEndpoint({ name: 'REPORTING WAREHOUSE' })]));

    await fill(user, dialog, { name });
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    const input = within(dialog).getByLabelText('Name');
    await waitFor(() => expect(input).toHaveFocus());
    expect(input).toHaveAttribute('aria-invalid', 'true');
    expect(input).toHaveAccessibleDescription(text);
  });

  it.each([
    ['', 'Enter an address.'],
    ['http://hooks.example.test/in', 'The address must start with https://.'],
    ['https://user:pw@hooks.example.test/in', 'The address must not hold a user name or password.'],
    ['https://hooks.example.test/in#part', 'The address must not hold a # part.'],
    ['https://10.0.0.5/in', 'This address is not allowed: it is not a public internet address.'],
    ['https://nowhere.example.test/in', "The address's host could not be found."],
  ])('refuses the address at its field, with the hint kept, and focuses it: %j', async (url, text) => {
    const { user, dialog } = await openAdd();

    await fill(user, dialog, { url });
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    const input = within(dialog).getByLabelText('Address (https)');
    await waitFor(() => expect(input).toHaveFocus());
    expect(input).toHaveAttribute('aria-invalid', 'true');
    expect(input).toHaveAccessibleDescription(`It must start with https://. ${text}`);
    expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument();
  });

  it('in Turkish, refuses an address inside the network in Turkish', async () => {
    const { user, dialog, missingKeys } = await openAdd(undefined, 'tr');

    await user.type(within(dialog).getByLabelText('Ad'), 'Rapor deposu');
    await user.type(within(dialog).getByLabelText('Adres (https)'), 'https://10.0.0.5/in');
    await user.click(within(dialog).getByRole('checkbox', { name: 'Aşama değişti' }));
    await user.type(within(dialog).getByLabelText('Doğrulama kodu'), '123456');
    await user.click(within(dialog).getByRole('button', { name: 'Ekle' }));

    await waitFor(() => expect(within(dialog).getByLabelText('Adres (https)')).toHaveAccessibleDescription(/Bu adrese izin verilmiyor: herkese açık bir internet adresi değil\./));
    expect(missingKeys).toEqual([]);
  });

  it('on an empty submit focuses the name, the first field refused, and still announces the missing code (VERIFY round 1, Info-4a)', async () => {
    const { user, dialog } = await openAdd();

    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Enter the code from your authenticator app.');
    await waitFor(() => expect(within(dialog).getByLabelText('Name')).toHaveFocus());
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(within(dialog).getByLabelText('Name')).toHaveFocus();
    expect(within(dialog).getByLabelText('Name')).toHaveAttribute('aria-invalid', 'true');
  });

  it('refuses no event chosen at the fieldset and focuses its first box', async () => {
    const { user, dialog } = await openAdd();

    await fill(user, dialog, { events: [] });
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    const group = within(dialog).getByRole('group', { name: 'Events' });
    await waitFor(() => expect(within(group).getByRole('checkbox', { name: 'Application added' })).toHaveFocus());
    expect(group).toHaveAccessibleDescription('Choose at least one event.');
  });

  it.each([
    ['', 'Enter the code from your authenticator app.'],
    ['000000', 'That code is not correct. Check the app and try again.'],
    ['999999', 'Too many failed attempts. Please try again later.'],
  ])('announces a missing, wrong or locked code (%j) and clears the field', async (code, text) => {
    const { user, dialog } = await openAdd();

    await fill(user, dialog, { code });
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(dialog).getByLabelText('Authenticator code')).toHaveValue('');
  });

  it('while checking the address, disables both buttons, shows Checking the address…, keeps Escape from closing and ignores a second press', async () => {
    const organization = webhooksOrganization();
    organization.respond('register', async () => {
      await delay(100);
      return HttpResponse.json({ id: 'new-1', secret: FAKE_WEBHOOK_SECRET });
    });
    const { user, dialog } = await openAdd(organization);

    await fill(user, dialog);
    await user.dblClick(within(dialog).getByRole('button', { name: 'Add' }));

    expect(within(dialog).getByRole('button', { name: 'Checking the address…' })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled();
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(await screen.findByLabelText('Signing secret')).toHaveValue(FAKE_WEBHOOK_SECRET);
    expect(organization.requests).toHaveLength(1);
  });

  it('says the limit was reached meanwhile and reloads the list', async () => {
    const organization = webhooksOrganization();
    const { user, dialog } = await openAdd(organization);
    organization.respond('register', () => problem(409, 'webhooks.limit'));
    organization.respond('list', () => HttpResponse.json({ endpoints: [aWebhookEndpoint({ name: 'Added elsewhere' })], maxEndpoints: 5 }));

    await fill(user, dialog);
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('At most 5 endpoints. Delete one to add another.');
    expect(await screen.findByText('Added elsewhere', { selector: 'td' })).toBeInTheDocument();
  });

  it('announces a server error and keeps the form', async () => {
    const organization = webhooksOrganization();
    organization.respond('register', () => problem(500, 'server'));
    const { user, dialog } = await openAdd(organization);

    await fill(user, dialog);
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The endpoint could not be added. Please try again.');
    expect(within(dialog).getByLabelText('Name')).toHaveValue('Reporting warehouse');
    expect(within(dialog).getByRole('button', { name: 'Add' })).toBeEnabled();
  });

  it('cancels with Escape and returns focus to Add endpoint', async () => {
    const { user, opener } = await openAdd();

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(opener).toHaveFocus();
  });
});
