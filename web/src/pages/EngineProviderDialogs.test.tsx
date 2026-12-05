import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ada, engineOrganization, meReturns, problem, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { ENGINE_KEY_URL, ENGINE_MODEL_URL, ENGINE_PROVIDER_URL } from './engineProviderApi';

const NEW_KEY = 'test-key-acme-organization-1111-9zZ1'; // gitleaks:allow fake provider key fixture, not a credential

async function openSetUp(language = 'en', extra: Parameters<typeof server.use> = []) {
  const organization = engineOrganization({});
  server.use(sessionContinues(), meReturns(ada), ...extra, ...organization.handlers);
  const { i18n } = renderApp(undefined, { route: '/engine-provider' });
  await i18n.changeLanguage(language);
  await screen.findByRole('heading', { name: language === 'en' ? 'Set-up' : 'Kurulum' });
  return organization;
}

const valueOf = (term: string) => within(screen.getByRole('region', { name: 'Set-up' })).getByText(term, { selector: 'dt' }).nextElementSibling as HTMLElement;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T12:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Change model (spec 0013, AC-1, AC-10)', () => {
  it('opens with the current model selected, saves, and the card shows it as not tested', async () => {
    const user = userEvent.setup();
    const organization = await openSetUp();
    const opener = screen.getByRole('button', { name: 'Change model' });

    await user.click(opener);
    const dialog = await screen.findByRole('dialog', { name: 'Change model' });
    const model = within(dialog).getByRole('combobox', { name: 'Model' });
    expect(model).toHaveDisplayValue('Claude Opus 5.5');
    await waitFor(() => expect(model).toHaveFocus());
    expect(within(dialog).getByText('The key stays. The new model is not tested yet.')).toBeInTheDocument();
    await user.selectOptions(model, 'claude-sonnet-5-5');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests.at(-1)?.body).toEqual({ model: 'claude-sonnet-5-5', version: 700 });
    expect(valueOf('Model')).toHaveTextContent('Claude Sonnet 5.5');
    expect(valueOf('API key')).toHaveTextContent('•••• 7Qx2');
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Set-up' })).toHaveFocus());
    expect(screen.getByRole('status')).toHaveTextContent('The model is changed.');
  });

  it('closes with Escape and returns focus to Change model', async () => {
    const user = userEvent.setup();
    await openSetUp();
    const opener = screen.getByRole('button', { name: 'Change model' });

    await user.click(opener);
    await screen.findByRole('dialog');
    await user.keyboard('{Escape}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(opener).toHaveFocus());
  });

  it.each([
    ['en', 'The engine provider was changed meanwhile. Reload to see its current state.', 'Reload'],
    ['tr', 'Motor sağlayıcısı bu arada değişti. Güncel hâlini görmek için yeniden yükleyin.', 'Yeniden yükle'],
  ])('says it changed meanwhile, with a Reload that reads the set-up again (%s)', async (language, text, reload) => {
    const user = userEvent.setup();
    let gets = 0;
    const counting = http.get(ENGINE_PROVIDER_URL, () => {
      gets += 1;
      return undefined;
    });
    await openSetUp(language, [http.post(ENGINE_MODEL_URL, () => problem(409, 'engine-provider.changed')), counting]);

    await user.click(screen.getByRole('button', { name: language === 'en' ? 'Change model' : 'Modeli değiştir' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: language === 'en' ? 'Save' : 'Kaydet' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(alert).toHaveFocus());
    const before = gets;
    await user.click(within(alert).getByRole('button', { name: reload }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(gets).toBeGreaterThan(before));
  });

  it('shows a server error and keeps the dialog open', async () => {
    const user = userEvent.setup();
    await openSetUp('en', [http.post(ENGINE_MODEL_URL, () => problem(500, 'server'))]);

    await user.click(screen.getByRole('button', { name: 'Change model' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The engine provider could not be saved. Please try again.');
  });
});

describe('Replace key (spec 0013, AC-1, AC-2, AC-10)', () => {
  it('opens with an empty password field, saves, and the card shows the new last four and Not tested', async () => {
    const user = userEvent.setup();
    const organization = await openSetUp();

    await user.click(screen.getByRole('button', { name: 'Replace key' }));
    const dialog = await screen.findByRole('dialog', { name: 'Replace key' });
    const key = within(dialog).getByLabelText('New API key');
    expect(key).toHaveAttribute('type', 'password');
    expect(key).toHaveValue('');
    await waitFor(() => expect(key).toHaveFocus());
    await user.type(key, NEW_KEY);
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests.at(-1)).toEqual({ method: 'POST', url: ENGINE_KEY_URL, body: { apiKey: NEW_KEY, version: 700 } });
    expect(valueOf('API key')).toHaveTextContent('•••• 9zZ1');
    expect(within(valueOf('Last test')).getByText('Not tested')).toBeInTheDocument();
    expect(document.body).not.toHaveTextContent(NEW_KEY);
  });

  it.each([
    ['en', 'test-key-short', 'The key is too short: at least 20 characters.'],
    ['tr', 'test-key-short', 'Anahtar çok kısa: en az 20 karakter.'],
  ])('refuses a short key at its field and focuses it (%s)', async (language, key, text) => {
    const user = userEvent.setup();
    await openSetUp(language);

    await user.click(screen.getByRole('button', { name: language === 'en' ? 'Replace key' : 'Anahtarı değiştir' }));
    const dialog = await screen.findByRole('dialog');
    const field = within(dialog).getByLabelText(language === 'en' ? 'New API key' : 'Yeni API anahtarı');
    await user.type(field, key);
    await user.click(within(dialog).getByRole('button', { name: language === 'en' ? 'Save' : 'Kaydet' }));

    expect(await within(dialog).findByText(text)).toBeInTheDocument();
    expect(field).toHaveAttribute('aria-invalid', 'true');
    await waitFor(() => expect(field).toHaveFocus());
  });
});

describe('Remove (spec 0013, AC-1, AC-10)', () => {
  it('confirms what it does, removes, and the screen shows the form again', async () => {
    const user = userEvent.setup();
    const organization = await openSetUp();

    await user.click(screen.getByRole('button', { name: 'Remove' }));
    const dialog = await screen.findByRole('dialog', { name: 'Remove the engine provider' });
    expect(within(dialog).getByText('The stored key is deleted for good; engine features stop until a provider is set up again.')).toBeInTheDocument();
    const confirm = within(dialog).getByRole('button', { name: 'Remove' });
    await waitFor(() => expect(confirm).toHaveFocus());
    await user.click(confirm);

    expect(await screen.findByRole('heading', { name: 'Not set up' })).toBeInTheDocument();
    expect(organization.setup).toBeNull();
    expect(organization.requests.at(-1)?.url).toContain('version=700');
    expect(screen.getByRole('status')).toHaveTextContent('The engine provider is removed.');
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Not set up' })).toHaveFocus());
  });

  it.each([
    [409, 'engine-provider.changed', 'The engine provider was changed meanwhile. Reload to see its current state.'],
    [500, 'server', 'The engine provider could not be removed. Please try again.'],
  ])('shows a refusal (%s) and keeps the set-up', async (status, code, text) => {
    const user = userEvent.setup();
    const organization = await openSetUp('en', [http.delete(ENGINE_PROVIDER_URL, () => problem(status, code))]);

    await user.click(screen.getByRole('button', { name: 'Remove' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Remove' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(text);
    expect(organization.setup).not.toBeNull();
  });

  it('shows Removing… while it runs, in Turkish too', async () => {
    const user = userEvent.setup();
    let release!: () => void;
    const held = new Promise<void>((resolve) => (release = resolve));
    await openSetUp('tr', [
      http.delete(ENGINE_PROVIDER_URL, async () => {
        await held;
        return problem(500, 'server');
      }),
    ]);

    await user.click(screen.getByRole('button', { name: 'Kaldır' }));
    const dialog = await screen.findByRole('dialog', { name: 'Motor sağlayıcısını kaldır' });
    await user.click(within(dialog).getByRole('button', { name: 'Kaldır' }));

    expect(await within(dialog).findByRole('button', { name: 'Kaldırılıyor…' })).toHaveAttribute('aria-busy', 'true');
    release();
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Motor sağlayıcısı kaldırılamadı.');
  });
});

describe('Busy dialogs keep focus and send once (spec 0013, VERIFY round 1, L-1, L-2; review L-3)', () => {
  it('keeps focus on Save while a model change is saved, and a second click or Enter sends nothing', async () => {
    const user = userEvent.setup();
    let saves = 0;
    let release!: () => void;
    const held = new Promise<void>((resolve) => (release = resolve));
    await openSetUp('en', [
      http.post(ENGINE_MODEL_URL, async () => {
        saves += 1;
        await held;
        return problem(500, 'server');
      }),
    ]);

    await user.click(screen.getByRole('button', { name: 'Change model' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));
    const busy = await within(dialog).findByRole('button', { name: 'Saving…' });
    expect(busy).toHaveAttribute('aria-disabled', 'true');
    expect(busy).not.toBeDisabled();
    await waitFor(() => expect(busy).toHaveFocus());
    await user.click(busy);
    await user.keyboard('{Enter}');
    release();

    await waitFor(() => expect(within(dialog).getByRole('alert')).toHaveFocus());
    expect(saves).toBe(1);
  });

  it('keeps focus on Remove while it runs, and a second click sends nothing', async () => {
    const user = userEvent.setup();
    let removes = 0;
    let release!: () => void;
    const held = new Promise<void>((resolve) => (release = resolve));
    await openSetUp('en', [
      http.delete(ENGINE_PROVIDER_URL, async () => {
        removes += 1;
        await held;
        return problem(500, 'server');
      }),
    ]);

    await user.click(screen.getByRole('button', { name: 'Remove' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Remove' }));
    const busy = await within(dialog).findByRole('button', { name: 'Removing…' });
    expect(busy).toHaveAttribute('aria-disabled', 'true');
    expect(busy).not.toBeDisabled();
    await waitFor(() => expect(busy).toHaveFocus());
    await user.click(busy);
    await user.keyboard('{Enter}');
    release();

    await waitFor(() => expect(within(dialog).getByRole('alert')).toHaveFocus());
    expect(removes).toBe(1);
  });

  it('keeps focus on Save while a new key is saved; the key field is never offered to a password manager', async () => {
    const user = userEvent.setup();
    let saves = 0;
    let release!: () => void;
    const held = new Promise<void>((resolve) => (release = resolve));
    await openSetUp('en', [
      http.post(ENGINE_KEY_URL, async () => {
        saves += 1;
        await held;
        return problem(500, 'server');
      }),
    ]);

    await user.click(screen.getByRole('button', { name: 'Replace key' }));
    const dialog = await screen.findByRole('dialog');
    const key = within(dialog).getByLabelText('New API key');
    expect(key).toHaveAttribute('autocomplete', 'new-password');
    expect(key).toHaveAttribute('data-1p-ignore');
    expect(key).toHaveAttribute('data-lpignore', 'true');
    await user.type(key, NEW_KEY);
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));
    const busy = await within(dialog).findByRole('button', { name: 'Saving…' });
    expect(busy).toHaveAttribute('aria-disabled', 'true');
    await waitFor(() => expect(busy).toHaveFocus());
    await user.click(busy);
    release();

    await waitFor(() => expect(within(dialog).getByRole('alert')).toHaveFocus());
    expect(saves).toBe(1);
  });

  it('clears the new key’s error on edit, and none stays beside Saving…', async () => {
    const user = userEvent.setup();
    let release!: () => void;
    const held = new Promise<void>((resolve) => (release = resolve));
    let hold = false;
    await openSetUp('en', [
      http.post(ENGINE_KEY_URL, async () => {
        if (!hold) return undefined;
        await held;
        return problem(500, 'server');
      }),
    ]);

    await user.click(screen.getByRole('button', { name: 'Replace key' }));
    const dialog = await screen.findByRole('dialog');
    const key = within(dialog).getByLabelText('New API key');
    await user.type(key, 'test-key-short');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));
    const text = 'The key is too short: at least 20 characters.';
    expect(await within(dialog).findByText(text)).toBeInTheDocument();

    await user.type(key, '-0123456789');
    expect(within(dialog).queryByText(text)).not.toBeInTheDocument();
    expect(key).not.toHaveAttribute('aria-invalid');

    await user.clear(key);
    await user.type(key, 'test-key-short');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(await within(dialog).findByText(text)).toBeInTheDocument();
    hold = true;
    key.focus();
    await user.keyboard('{Enter}');
    expect(await within(dialog).findByRole('button', { name: 'Saving…' })).toBeInTheDocument();
    expect(within(dialog).queryByText(text)).not.toBeInTheDocument();
    release();
    await within(dialog).findByRole('alert');
  });
});
