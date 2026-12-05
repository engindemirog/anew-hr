import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ada, engineOrganization, meReturns, problem, sam, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { ENGINE_PROVIDER_URL, ENGINE_TEST_URL, engineRemoveUrl, type EngineProviderSetup } from './engineProviderApi';

const KEY = 'test-key-acme-organization-0000-7Qx2'; // gitleaks:allow fake provider key fixture, not a credential
const INVALID_CHARACTERS = 'The key can hold only the letters, digits and symbols of an English keyboard: no spaces, tabs, accented letters or other characters.';

async function open(language = 'en', organization = engineOrganization(), user = ada) {
  server.use(sessionContinues(), meReturns(user), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/engine-provider' });
  await rendered.i18n.changeLanguage(language);
  return { ...rendered, organization };
}

const setUpOrganization = (setup: Partial<EngineProviderSetup> = {}) => engineOrganization(setup);
const card = () => screen.getByRole('region', { name: /^(Set-up|Kurulum)$/ });
const valueOf = (term: string) => within(card()).getByText(term, { selector: 'dt' }).nextElementSibling as HTMLElement;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T12:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Engine provider screen (spec 0013, AC-1, AC-4, AC-5, AC-10)', () => {
  it.each([
    ['en', 'Not set up', 'Candidate identity never reaches the provider.', 'Provider', 'Model', 'API key', 'Claude Opus 5.5'],
    ['tr', 'Kurulmadı', 'Adayın kimliği sağlayıcıya asla ulaşmaz.', 'Sağlayıcı', 'Model', 'API anahtarı', 'Claude Opus 5.5'],
  ])('not set up: explains, shows the notice and the form with Opus preselected and an empty password field (%s)', async (language, heading, notice, provider, model, apiKey, opus) => {
    const { missingKeys } = await open(language);

    expect(await screen.findByRole('heading', { name: heading })).toBeInTheDocument();
    expect(screen.getByText(notice)).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: provider })).toHaveDisplayValue('Anthropic');
    expect(screen.getByRole('combobox', { name: model })).toHaveDisplayValue(opus);
    const key = screen.getByLabelText(apiKey);
    expect(key).toHaveAttribute('type', 'password');
    // No saved password offered and no password manager filling it (review L-3, VERIFY Info-6).
    expect(key).toHaveAttribute('autocomplete', 'new-password');
    expect(key).toHaveAttribute('data-1p-ignore');
    expect(key).toHaveAttribute('data-lpignore', 'true');
    expect(key).toHaveValue('');
    expect(key).toHaveAccessibleDescription(/not shown again|bir daha gösterilmez/);
    expect(missingKeys).toEqual([]);
  });

  it('saves the set-up: the card shows the key only as its last four, Not tested, and focus moves to the card', async () => {
    const user = userEvent.setup();
    const { organization } = await open();

    await user.selectOptions(await screen.findByRole('combobox', { name: 'Model' }), 'claude-sonnet-5-5');
    await user.type(screen.getByLabelText('API key'), KEY);
    await user.click(screen.getByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('heading', { name: 'Set-up' })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Set-up' })).toHaveFocus());
    expect(organization.requests[0].body).toEqual({ provider: 'Anthropic', model: 'claude-sonnet-5-5', apiKey: KEY });
    expect(valueOf('Model')).toHaveTextContent('Claude Sonnet 5.5');
    expect(valueOf('API key')).toHaveTextContent('•••• 7Qx2');
    expect(within(valueOf('API key')).getByLabelText('Key ending in 7Qx2')).toBeInTheDocument();
    expect(within(valueOf('Last test')).getByText('Not tested')).toHaveClass('engine-outcome-neutral');
    expect(screen.getByRole('status')).toHaveTextContent('The engine provider is set up.');
    expect(document.body).not.toHaveTextContent(KEY);
  });

  it.each([
    ['test-key-0123456789', 'The key is too short: at least 20 characters.'],
    ['test-key-0123 456789-abcd', INVALID_CHARACTERS],
    ['test-key-şifreğüç-456789-abcd', INVALID_CHARACTERS],
    ['', 'Enter the API key.'],
  ])('refuses a key at its field and focuses it: %j', async (key, text) => {
    const user = userEvent.setup();
    await open();

    if (key) await user.type(await screen.findByLabelText('API key'), key);
    await user.click(await screen.findByRole('button', { name: 'Save' }));

    const field = screen.getByLabelText('API key');
    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(field).toHaveAttribute('aria-invalid', 'true');
    await waitFor(() => expect(field).toHaveFocus());
  });

  it('shows Saving… while the set-up is saved, then a server error, announced and focused (tr)', async () => {
    const user = userEvent.setup();
    let release!: () => void;
    const held = new Promise<void>((resolve) => (release = resolve));
    const organization = engineOrganization();
    server.use(
      sessionContinues(),
      meReturns(ada),
      http.put(ENGINE_PROVIDER_URL, async () => {
        await held;
        return problem(500, 'server');
      }),
      ...organization.handlers,
    );
    const { i18n } = renderApp(undefined, { route: '/engine-provider' });
    await i18n.changeLanguage('tr');

    await user.type(await screen.findByLabelText('API anahtarı'), KEY);
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByRole('button', { name: 'Kaydediliyor…' })).toHaveAttribute('aria-busy', 'true');
    release();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Motor sağlayıcısı kaydedilemedi. Lütfen tekrar deneyin.');
    await waitFor(() => expect(alert).toHaveFocus());
  });

  it('says a provider was set up meanwhile, and Reload shows it', async () => {
    const user = userEvent.setup();
    const organization = engineOrganization();
    await open('en', organization);
    await screen.findByLabelText('API key');
    // Someone else saves first: this save is refused as "exists".
    await fetch(new URL(ENGINE_PROVIDER_URL, window.location.href), { method: 'PUT', body: JSON.stringify({ provider: 'Anthropic', model: 'claude-opus-5-5', apiKey: KEY }) });

    await user.type(screen.getByLabelText('API key'), 'test-key-acme-organization-1111-9zZ1');
    await user.click(screen.getByRole('button', { name: 'Save' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('A provider was set up meanwhile. Reload to see it.');
    await user.click(within(alert).getByRole('button', { name: 'Reload' }));
    expect(await screen.findByRole('heading', { name: 'Set-up' })).toBeInTheDocument();
    expect(valueOf('API key')).toHaveTextContent('•••• 7Qx2');
  });

  it('shows the set-up in Turkish with the outcome as a word, not colour alone', async () => {
    await open('tr', setUpOrganization({ lastTestOutcome: 'KeyRejected', lastTestedAt: '2026-12-05T08:00:00Z' }));

    expect(await screen.findByRole('heading', { name: 'Kurulum' })).toBeInTheDocument();
    expect(within(valueOf('Son test')).getByText('Anahtar reddedildi')).toHaveClass('status-badge', 'engine-outcome-danger');
    for (const action of ['Bağlantıyı test et', 'Modeli değiştir', 'Anahtarı değiştir', 'Kaldır']) {
      expect(screen.getByRole('button', { name: action })).toBeInTheDocument();
    }
  });

  it.each([
    ['Connected', 'Connected'],
    ['KeyRejected', 'Key rejected'],
    ['ModelNotAvailable', 'Model not available'],
    ['Unreachable', 'Provider unreachable'],
    ['RateLimited', 'Rate limited'],
  ] as const)('tests the connection: running, then %s announced', async (outcome, word) => {
    const user = userEvent.setup();
    const organization = setUpOrganization();
    organization.outcome = outcome;
    let release!: () => void;
    const held = new Promise<void>((resolve) => (release = resolve));
    // The first matching handler answers: the held test, then the organization's other requests.
    server.use(
      sessionContinues(),
      meReturns(ada),
      http.post(ENGINE_TEST_URL, async () => {
        await held;
        return HttpResponse.json({ outcome, testedAt: '2026-12-05T11:00:00Z', kept: true });
      }),
      ...organization.handlers,
    );
    const { i18n } = renderApp(undefined, { route: '/engine-provider' });
    await i18n.changeLanguage('en');

    await user.click(await screen.findByRole('button', { name: 'Test connection' }));
    expect(await screen.findByRole('button', { name: 'Testing the connection…' })).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByRole('status')).toHaveTextContent('Testing the connection…');
    release();

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent(`Connection test: ${word}.`));
    expect(screen.getByRole('button', { name: 'Test connection' })).toBeEnabled();
  });

  it('shows the outcome on the card after a test, with its time', async () => {
    const user = userEvent.setup();
    const organization = setUpOrganization();
    organization.outcome = 'RateLimited';
    await open('en', organization);

    await user.click(await screen.findByRole('button', { name: 'Test connection' }));

    await waitFor(() => expect(within(valueOf('Last test')).getByText('Rate limited')).toHaveClass('engine-outcome-warning'));
    expect(valueOf('Last test').textContent).toMatch(/2026/);
  });

  it('says a test was not kept when the set-up changed while it ran', async () => {
    const user = userEvent.setup();
    server.use(http.post(ENGINE_TEST_URL, () => HttpResponse.json({ outcome: 'Connected', testedAt: '2026-12-05T11:00:00Z', kept: false })));
    const organization = setUpOrganization();
    server.use(sessionContinues(), meReturns(ada), ...organization.handlers.filter((h) => !h.info.header.includes(ENGINE_TEST_URL)));
    const { i18n } = renderApp(undefined, { route: '/engine-provider' });
    await i18n.changeLanguage('en');

    await user.click(await screen.findByRole('button', { name: 'Test connection' }));

    expect(await screen.findByText('Connection test: Connected. The set-up changed while it ran, so the result is not kept.')).toBeInTheDocument();
  });

  it.each([
    [409, 'engine-provider.changed', 'The engine provider was changed meanwhile. Reload to see its current state.'],
    [500, 'server', 'The connection could not be tested. Please try again.'],
  ])('announces a refused test (%s) and focuses it', async (status, code, text) => {
    const user = userEvent.setup();
    const organization = setUpOrganization();
    server.use(sessionContinues(), meReturns(ada), ...organization.handlers.filter((h) => !h.info.header.includes(ENGINE_TEST_URL)), http.post(ENGINE_TEST_URL, () => problem(status, code)));
    const { i18n } = renderApp(undefined, { route: '/engine-provider' });
    await i18n.changeLanguage('en');

    await user.click(await screen.findByRole('button', { name: 'Test connection' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(alert).toHaveFocus());
    if (status === 409) expect(within(alert).getByRole('button', { name: 'Reload' })).toBeInTheDocument();
  });

  it.each([
    ['en', 'Loading the engine provider…'],
    ['tr', 'Motor sağlayıcısı yükleniyor…'],
  ])('shows the loading state (%s)', async (language, text) => {
    server.use(
      http.get(ENGINE_PROVIDER_URL, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );
    server.use(sessionContinues(), meReturns(ada));
    const { i18n } = renderApp(undefined, { route: '/engine-provider' });
    await i18n.changeLanguage(language);

    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it.each([
    ['en', 'The engine provider could not be loaded.', 'Try again'],
    ['tr', 'Motor sağlayıcısı yüklenemedi.', 'Tekrar dene'],
  ])('shows the error state with a retry that loads it (%s)', async (language, text, retry) => {
    const user = userEvent.setup();
    const organization = engineOrganization();
    let fail = true;
    server.use(
      sessionContinues(),
      meReturns(ada),
      http.get(ENGINE_PROVIDER_URL, () => (fail ? problem(500, 'server') : HttpResponse.json({ configured: false, setup: null, choices: [] }))),
      ...organization.handlers,
    );
    const { i18n } = renderApp(undefined, { route: '/engine-provider' });
    await i18n.changeLanguage(language);

    expect(await screen.findByText(text)).toBeInTheDocument();
    fail = false;
    await user.click(screen.getByRole('button', { name: retry }));
    expect(await screen.findByRole('heading', { name: language === 'en' ? 'Not set up' : 'Kurulmadı' })).toBeInTheDocument();
  });

  it.each([
    ['en', 'Only an Administrator can set up the engine provider.'],
    ['tr', 'Motor sağlayıcısını yalnızca bir Yönetici kurabilir.'],
  ])('shows no permission to another role (%s)', async (language, text) => {
    server.use(http.get(ENGINE_PROVIDER_URL, () => problem(403, 'auth.forbidden')));
    server.use(sessionContinues(), meReturns(sam));
    const { i18n } = renderApp(undefined, { route: '/engine-provider' });
    await i18n.changeLanguage(language);

    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it('shows Engine provider in an Administrator’s navigation after Languages, and not to another role', async () => {
    await open();
    await screen.findByRole('link', { name: 'Engine provider' });
    const links = screen.getAllByRole('link').map((link) => link.textContent);
    expect(links.indexOf('Engine provider')).toBe(links.indexOf('Languages') + 1);
    expect(screen.getByRole('link', { name: 'Engine provider' })).toHaveAttribute('aria-current', 'page');
  });

  it('does not show Engine provider in another role’s navigation', async () => {
    server.use(sessionContinues(), meReturns(sam));
    renderApp();
    expect(await screen.findByRole('link', { name: /Security|My security/ })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Engine provider' })).not.toBeInTheDocument();
  });

  it('says the set-up was removed meanwhile as changed meanwhile, and Reload shows the form (review L-4)', async () => {
    const user = userEvent.setup();
    const organization = setUpOrganization();
    await open('en', organization);
    const button = await screen.findByRole('button', { name: 'Test connection' });
    // Another Administrator removes the set-up: this test is refused as not configured.
    await fetch(new URL(engineRemoveUrl(700), window.location.href), { method: 'DELETE' });
    expect(organization.setup).toBeNull();

    await user.click(button);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('The engine provider was changed meanwhile. Reload to see its current state.');
    await waitFor(() => expect(alert).toHaveFocus());
    await user.click(within(alert).getByRole('button', { name: 'Reload' }));
    expect(await screen.findByRole('heading', { name: 'Not set up' })).toBeInTheDocument();
  });

  it('keeps focus on Test connection while it runs and after, and sends nothing more on a second click or Enter (VERIFY L-1)', async () => {
    const user = userEvent.setup();
    const organization = setUpOrganization();
    let tests = 0;
    let release!: () => void;
    const held = new Promise<void>((resolve) => (release = resolve));
    server.use(
      sessionContinues(),
      meReturns(ada),
      http.post(ENGINE_TEST_URL, async () => {
        tests += 1;
        await held;
        return HttpResponse.json({ outcome: 'Connected', testedAt: '2026-12-05T11:00:00Z', kept: true });
      }),
      ...organization.handlers,
    );
    const { i18n } = renderApp(undefined, { route: '/engine-provider' });
    await i18n.changeLanguage('en');

    const button = await screen.findByRole('button', { name: 'Test connection' });
    await user.click(button);
    const busy = await screen.findByRole('button', { name: 'Testing the connection…' });
    expect(busy).toBe(button);
    expect(busy).toHaveAttribute('aria-disabled', 'true');
    expect(busy).not.toBeDisabled();
    await waitFor(() => expect(busy).toHaveFocus());
    await user.click(busy);
    await user.keyboard('{Enter}');
    release();

    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Connection test: Connected.'));
    expect(tests).toBe(1);
    const ready = screen.getByRole('button', { name: 'Test connection' });
    expect(ready).not.toHaveAttribute('aria-disabled');
    await waitFor(() => expect(ready).toHaveFocus());
  });

  it('keeps focus on Save while the set-up is saved and sends it once (VERIFY L-1)', async () => {
    const user = userEvent.setup();
    const organization = engineOrganization();
    let saves = 0;
    let release!: () => void;
    const held = new Promise<void>((resolve) => (release = resolve));
    server.use(
      sessionContinues(),
      meReturns(ada),
      http.put(ENGINE_PROVIDER_URL, async () => {
        saves += 1;
        await held;
        return problem(500, 'server');
      }),
      ...organization.handlers,
    );
    const { i18n } = renderApp(undefined, { route: '/engine-provider' });
    await i18n.changeLanguage('en');

    await user.type(await screen.findByLabelText('API key'), KEY);
    await user.click(screen.getByRole('button', { name: 'Save' }));
    const busy = await screen.findByRole('button', { name: 'Saving…' });
    expect(busy).toHaveAttribute('aria-disabled', 'true');
    expect(busy).not.toBeDisabled();
    await waitFor(() => expect(busy).toHaveFocus());
    await user.click(busy);
    await user.keyboard('{Enter}');
    release();

    await waitFor(() => expect(screen.getByRole('alert')).toHaveFocus());
    expect(saves).toBe(1);
  });

  it('clears a key error as soon as the key is edited, and none stays beside Saving… (VERIFY L-2)', async () => {
    const user = userEvent.setup();
    const organization = engineOrganization();
    let release!: () => void;
    const held = new Promise<void>((resolve) => (release = resolve));
    server.use(sessionContinues(), meReturns(ada), ...organization.handlers);
    const { i18n } = renderApp(undefined, { route: '/engine-provider' });
    await i18n.changeLanguage('en');

    const field = await screen.findByLabelText('API key');
    await user.type(field, 'test-key-0123 456789-abcd');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText(INVALID_CHARACTERS)).toBeInTheDocument();

    await user.clear(field);
    expect(screen.queryByText(INVALID_CHARACTERS)).not.toBeInTheDocument();
    expect(field).not.toHaveAttribute('aria-invalid');

    // Refused again, then corrected and saved while the request is held: no error beside "Saving…".
    await user.type(field, 'test-key-0123 456789-abcd');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText(INVALID_CHARACTERS)).toBeInTheDocument();
    server.use(
      http.put(ENGINE_PROVIDER_URL, async () => {
        await held;
        return problem(500, 'server');
      }),
    );
    field.focus();
    await user.keyboard('{Enter}');
    expect(await screen.findByRole('button', { name: 'Saving…' })).toBeInTheDocument();
    expect(screen.queryByText(INVALID_CHARACTERS)).not.toBeInTheDocument();
    expect(field).not.toHaveAttribute('aria-invalid');
    release();
    await screen.findByRole('alert');
  });

  it('lays the set-up out as brief Screen 1 key-value rows (VERIFY Info-3)', async () => {
    await open('en', setUpOrganization());

    await screen.findByRole('heading', { name: 'Set-up' });
    const list = card().querySelector('dl');
    expect(list).toHaveClass('engine-info');
    expect(list).not.toHaveClass('details-list');
    const rows = [...list!.children];
    expect(rows).toHaveLength(5);
    for (const row of rows) expect(row).toHaveClass('profile-item');
  });
});
