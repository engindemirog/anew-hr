import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ada, meReturns, problem, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { USERS_URL } from './userBadges';

const TOKEN = 'abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQ';
const users = [{ id: '1', fullName: 'Ada Admin', email: 'ada@acme.test', role: 'Admin', status: 'Active' }];
const rita = { id: '2', fullName: 'Rita Recruiter', email: 'rita@acme.test', role: 'HrSpecialist', status: 'Invited' };

function usersList() {
  let list = users;
  return {
    handler: http.get(USERS_URL, () => HttpResponse.json({ users: list })),
    add: (user: typeof rita) => (list = [...users, user]),
  };
}

async function openAddUser(language?: string) {
  const list = usersList();
  server.use(sessionContinues(), meReturns(ada), list.handler);
  const { i18n } = renderApp(undefined, { route: '/users' });
  if (language) await i18n.changeLanguage(language);
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: language === 'tr' ? 'Kullanıcı ekle' : 'Add user' });
  await user.click(opener);
  return { user, opener, list };
}

describe('Add user and the setup link (spec 0005, AC-1, AC-2, AC-12)', () => {
  it('adds a user, shows the link once with a copy that is announced, and lists them as Invited', async () => {
    const { user, opener, list } = await openAddUser();
    let sent: unknown;
    server.use(
      http.post(USERS_URL, async ({ request }) => {
        sent = await request.json();
        list.add(rita);
        return HttpResponse.json({ userId: '2', token: TOKEN, validUntil: '2026-12-07T09:00:00Z' }, { headers: { 'Cache-Control': 'no-store' } });
      }),
    );

    const dialog = screen.getByRole('dialog', { name: 'Add user' });
    expect(within(dialog).getByLabelText('Full name')).toHaveFocus();
    await user.type(within(dialog).getByLabelText('Full name'), 'Rita Recruiter');
    await user.type(within(dialog).getByLabelText('E-mail address'), 'rita@acme.test');
    await user.selectOptions(within(dialog).getByLabelText('Role'), 'HR Specialist');
    await user.click(within(dialog).getByRole('button', { name: 'Add user' }));

    const panel = await screen.findByRole('dialog', { name: 'Setup link' });
    expect(sent).toEqual({ fullName: 'Rita Recruiter', email: 'rita@acme.test', role: 'HrSpecialist' });
    const link = within(panel).getByLabelText('Setup link');
    expect(link).toHaveValue(`${window.location.origin}/set-password#t=${TOKEN}`);
    expect(link).toHaveAttribute('readonly');
    expect(within(panel).getByText(/Send this link to Rita Recruiter/)).toBeInTheDocument();

    await waitFor(() => expect(within(panel).getByRole('button', { name: 'Copy link' })).toHaveFocus()); // the new dialog focuses in its mount effect (as B-52)
    await user.keyboard('{Enter}');
    expect(await navigator.clipboard.readText()).toBe(`${window.location.origin}/set-password#t=${TOKEN}`);
    expect(within(panel).getByText('The link is copied.')).toHaveAttribute('role', 'status');

    await user.click(within(panel).getByRole('button', { name: 'Done' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.queryByDisplayValue(new RegExp(TOKEN))).not.toBeInTheDocument();
    expect(opener).toHaveFocus();
    const row = (await screen.findByRole('link', { name: 'Rita Recruiter' })).closest('tr')!;
    expect(within(row).getByText('Invited')).toHaveClass('user-status-Invited');
  });

  it('shows each refusal at its field and an e-mail already used at the e-mail field', async () => {
    const { user } = await openAddUser();
    server.use(http.post(USERS_URL, () => problem(400, 'validation', { fullName: ['validation.too-long'], email: ['validation.email'] })));
    const dialog = screen.getByRole('dialog', { name: 'Add user' });

    await user.click(within(dialog).getByRole('button', { name: 'Add user' }));

    const name = within(dialog).getByLabelText('Full name');
    expect(await within(dialog).findByText('This is too long: at most 100 characters.')).toBeInTheDocument();
    expect(name).toHaveAttribute('aria-invalid', 'true');
    await waitFor(() => expect(name).toHaveFocus());
    expect(within(dialog).getByText('Enter a valid e-mail address.')).toBeInTheDocument();

    server.use(http.post(USERS_URL, () => problem(409, 'users.email-taken')));
    await user.click(within(dialog).getByRole('button', { name: 'Add user' }));
    const email = within(dialog).getByLabelText('E-mail address');
    expect(await within(dialog).findByText('This e-mail address is already used.')).toBeInTheDocument();
    await waitFor(() => expect(email).toHaveFocus());
    expect(email).toHaveAccessibleDescription('This e-mail address is already used.');
  });

  it('shows saving, then a server error that is announced', async () => {
    const { user } = await openAddUser();
    let release!: () => void;
    const answer = new Promise<void>((resolve) => (release = resolve)); // held while saving is asserted (as B-53)
    server.use(
      http.post(USERS_URL, async () => {
        await answer;
        return HttpResponse.error();
      }),
    );
    const dialog = screen.getByRole('dialog', { name: 'Add user' });

    await user.click(within(dialog).getByRole('button', { name: 'Add user' }));
    expect(within(dialog).getByRole('button', { name: 'Adding…' })).toBeDisabled();
    release();

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent('The user could not be added. Please try again.');
    await waitFor(() => expect(alert).toHaveFocus());
  });

  it('closes with Cancel or Escape and returns focus to Add user', async () => {
    const { user, opener } = await openAddUser();

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(opener).toHaveFocus();

    await user.keyboard('{Enter}');
    await user.click(within(screen.getByRole('dialog', { name: 'Add user' })).getByRole('button', { name: 'Cancel' }));
    expect(opener).toHaveFocus();
  });

  it('works in Turkish', async () => {
    const { user } = await openAddUser('tr');
    server.use(http.post(USERS_URL, () => HttpResponse.json({ userId: '2', token: TOKEN, validUntil: '2026-12-07T09:00:00Z' })));
    const dialog = screen.getByRole('dialog', { name: 'Kullanıcı ekle' });

    expect(within(dialog).getByLabelText('Ad soyad')).toBeInTheDocument();
    expect(within(dialog).getByRole('option', { name: 'İK Uzmanı' })).toBeInTheDocument();
    await user.type(within(dialog).getByLabelText('Ad soyad'), 'Rita');
    await user.type(within(dialog).getByLabelText('E-posta adresi'), 'rita@acme.test');
    await user.click(within(dialog).getByRole('button', { name: 'Kullanıcı ekle' }));

    const panel = await screen.findByRole('dialog', { name: 'Kurulum bağlantısı' });
    expect(within(panel).getByRole('button', { name: 'Bağlantıyı kopyala' })).toBeInTheDocument();
  });
});
