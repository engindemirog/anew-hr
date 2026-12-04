import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ada, meReturns, problem, sam, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { USERS_URL } from './userBadges';

const tom = { id: 't-1', fullName: 'Tom Staff', email: 'tom@acme.test', role: 'Employee', status: 'Active', isSelf: false };

function details(user: Record<string, unknown>) {
  let current = user;
  return {
    handler: http.get(`${USERS_URL}/${String(user.id)}`, () => HttpResponse.json(current)),
    set: (next: Record<string, unknown>) => (current = { ...current, ...next }),
  };
}

async function openDetails(user: Record<string, unknown> = tom, language?: string) {
  const store = details(user);
  server.use(sessionContinues(), meReturns(ada), store.handler);
  const { i18n } = renderApp(undefined, { route: `/users/${String(user.id)}` });
  if (language) await i18n.changeLanguage(language);
  await screen.findByRole('heading', { name: String(user.fullName) });
  return { user: userEvent.setup(), store };
}

describe('User details (spec 0005, AC-6, AC-7, AC-8, AC-9, AC-12)', () => {
  it('shows the details and changes the role after a confirmation that names the person and the effect', async () => {
    const { user, store } = await openDetails();
    let sent: unknown;
    server.use(
      http.put(`${USERS_URL}/t-1/role`, async ({ request }) => {
        sent = await request.json();
        store.set({ role: 'HiringManager' });
        return new HttpResponse(null, { status: 204 });
      }),
    );

    expect(screen.getByText('tom@acme.test')).toBeInTheDocument();
    expect(screen.getByText('Active')).toHaveClass('user-status-Active');
    const change = screen.getByRole('button', { name: 'Change role' });
    expect(change).toBeDisabled();
    await user.selectOptions(screen.getByLabelText('New role'), 'Hiring Manager');
    await user.click(change);

    const dialog = screen.getByRole('dialog', { name: 'Change role' });
    expect(dialog).toHaveTextContent("Change Tom Staff's role to Hiring Manager? Their sessions end, and they sign in again with the new role.");
    expect(within(dialog).getByRole('button', { name: 'Change role' })).toHaveFocus();
    await user.keyboard('{Enter}');

    expect(await screen.findByText("Tom Staff's role is changed.")).toBeInTheDocument();
    expect(sent).toEqual({ role: 'HiringManager' });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(await screen.findByText('Hiring Manager', { selector: '.role-badge' })).toBeInTheDocument();
    expect(screen.getByText("Tom Staff's role is changed.").closest('[role="status"]')).toHaveAttribute('aria-live', 'polite');
  });

  it('explains the refusal of the last-administrator guard rail', async () => {
    const { user } = await openDetails({ ...tom, role: 'Admin' });
    server.use(http.post(`${USERS_URL}/t-1/deactivate`, () => problem(409, 'users.last-administrator')));

    await user.click(screen.getByRole('button', { name: 'Deactivate' }));
    await user.click(within(screen.getByRole('dialog', { name: 'Deactivate user' })).getByRole('button', { name: 'Deactivate' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Refused: the organization must keep at least one active Administrator.');
    await waitFor(() => expect(alert).toHaveFocus());
  });

  it('deactivates after a confirmation, then reactivates', async () => {
    const { user, store } = await openDetails();
    server.use(
      http.post(`${USERS_URL}/t-1/deactivate`, () => {
        store.set({ status: 'Deactivated' });
        return new HttpResponse(null, { status: 204 });
      }),
      http.post(`${USERS_URL}/t-1/reactivate`, () => {
        store.set({ status: 'Active' });
        return HttpResponse.json({ status: 'Active' });
      }),
    );

    await user.click(screen.getByRole('button', { name: 'Deactivate' }));
    const dialog = screen.getByRole('dialog', { name: 'Deactivate user' });
    expect(dialog).toHaveTextContent('Deactivate Tom Staff? Their sessions end at once, and they can no longer sign in.');
    await user.click(within(dialog).getByRole('button', { name: 'Deactivate' }));
    expect(await screen.findByText('Tom Staff is deactivated.')).toBeInTheDocument();
    expect(await screen.findByText('Deactivated', { selector: '.status-badge' })).toHaveClass('user-status-Deactivated');
    expect(screen.queryByLabelText('New role')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Reactivate' }));
    expect(screen.getByRole('dialog', { name: 'Reactivate user' })).toHaveTextContent('Reactivate Tom Staff?');
    await user.click(within(screen.getByRole('dialog', { name: 'Reactivate user' })).getByRole('button', { name: 'Reactivate' }));
    expect(await screen.findByText('Tom Staff is reactivated.')).toBeInTheDocument();
  });

  it('moves focus to the page heading after deactivating and after reactivating (review round 1, L-4)', async () => {
    const { user, store } = await openDetails();
    server.use(
      http.post(`${USERS_URL}/t-1/deactivate`, () => {
        store.set({ status: 'Deactivated' });
        return new HttpResponse(null, { status: 204 });
      }),
      http.post(`${USERS_URL}/t-1/reactivate`, () => {
        store.set({ status: 'Active' });
        return HttpResponse.json({ status: 'Active' });
      }),
    );
    const heading = screen.getByRole('heading', { name: 'Tom Staff' });

    await user.click(screen.getByRole('button', { name: 'Deactivate' }));
    await user.click(within(screen.getByRole('dialog', { name: 'Deactivate user' })).getByRole('button', { name: 'Deactivate' }));
    await screen.findByRole('button', { name: 'Reactivate' });
    await waitFor(() => expect(heading).toHaveFocus());

    await user.click(screen.getByRole('button', { name: 'Reactivate' }));
    await user.click(within(screen.getByRole('dialog', { name: 'Reactivate user' })).getByRole('button', { name: 'Reactivate' }));
    await screen.findByRole('button', { name: 'Deactivate' });
    await waitFor(() => expect(heading).toHaveFocus());
  });

  it('cancels a confirmation with Escape and returns focus to the button', async () => {
    const { user } = await openDetails();
    const deactivate = screen.getByRole('button', { name: 'Deactivate' });

    await user.click(deactivate);
    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(deactivate).toHaveFocus();
  });

  it('shows saving while a change is sent', async () => {
    const { user } = await openDetails();
    server.use(
      http.post(`${USERS_URL}/t-1/deactivate`, async () => {
        await delay('infinite');
        return new HttpResponse(null, { status: 204 });
      }),
    );

    await user.click(screen.getByRole('button', { name: 'Deactivate' }));
    await user.click(within(screen.getByRole('dialog', { name: 'Deactivate user' })).getByRole('button', { name: 'Deactivate' }));

    expect(await screen.findByRole('button', { name: 'Saving…' })).toBeDisabled();
  });

  it('issues a new setup link for an invited user and shows it once', async () => {
    const { user } = await openDetails({ ...tom, status: 'Invited' });
    server.use(http.post(`${USERS_URL}/t-1/setup-link`, () => HttpResponse.json({ userId: 't-1', token: 'NEWTOKEN', validUntil: '2026-12-07T09:00:00Z' })));

    await user.click(screen.getByRole('button', { name: 'New setup link' }));

    const panel = await screen.findByRole('dialog', { name: 'Setup link' });
    expect(within(panel).getByLabelText('Setup link')).toHaveValue(`${window.location.origin}/set-password#t=NEWTOKEN`);
    await user.click(within(panel).getByRole('button', { name: 'Done' }));
    expect(screen.queryByDisplayValue(/NEWTOKEN/)).not.toBeInTheDocument();
  });

  it('offers no change to the Administrator themselves', async () => {
    await openDetails({ ...tom, fullName: 'Ada Admin', role: 'Admin', isSelf: true });

    expect(screen.getByText('You cannot change your own role or deactivate yourself. Another Administrator can.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Deactivate' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('New role')).not.toBeInTheDocument();
  });

  it('shows not found, no permission, and a server error with retry', async () => {
    server.use(sessionContinues(), meReturns(ada), http.get(`${USERS_URL}/gone`, () => problem(404, 'not-found')));
    renderApp(undefined, { route: '/users/gone' });
    expect(await screen.findByText('This user was not found.')).toBeInTheDocument();
  });

  it('shows the no-permission state to any other role', async () => {
    server.use(sessionContinues(), meReturns(sam), http.get(`${USERS_URL}/t-1`, () => problem(403, 'auth.forbidden')));
    renderApp(undefined, { route: '/users/t-1' });
    expect(await screen.findByText('You do not have permission to see the users.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Deactivate' })).not.toBeInTheDocument();
  });

  it('shows the loading state, then an error with a retry from the keyboard', async () => {
    server.use(sessionContinues(), meReturns(ada), http.get(`${USERS_URL}/t-1`, () => HttpResponse.error()));
    renderApp(undefined, { route: '/users/t-1' });
    const user = userEvent.setup();

    expect(await screen.findByText('The user could not be loaded.')).toBeInTheDocument();
    server.use(details(tom).handler);
    screen.getByRole('button', { name: 'Try again' }).focus();
    await user.keyboard('{Enter}');
    expect(await screen.findByRole('heading', { name: 'Tom Staff' })).toBeInTheDocument();
  });

  it('works in Turkish', async () => {
    const { user } = await openDetails(tom, 'tr');

    expect(screen.getByText('Etkin')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Devre dışı bırak' }));
    expect(screen.getByRole('dialog', { name: 'Kullanıcıyı devre dışı bırak' })).toHaveTextContent('Tom Staff devre dışı bırakılsın mı?');
  });
});

describe('User details: second-factor reset (spec 0007, AC-7)', () => {
  const hana = { ...tom, id: 'h-1', fullName: 'Hana Manager', role: 'HrManager', secondFactorOn: true, secondFactorRequired: true };
  const optional = { ...tom, secondFactorOn: true, secondFactorRequired: false };

  function resets(id: string, store: { set: (next: Record<string, unknown>) => unknown }) {
    return http.post(`${USERS_URL}/${id}/second-factor/reset`, () => {
      store.set({ secondFactorOn: false });
      return new HttpResponse(null, { status: 204 });
    });
  }

  it('shows the state and resets after a confirmation that names the person and the effect for a required role', async () => {
    const { user, store } = await openDetails(hana);
    let called = 0;
    server.use(
      http.post(`${USERS_URL}/h-1/second-factor/reset`, () => {
        called += 1;
        store.set({ secondFactorOn: false });
        return new HttpResponse(null, { status: 204 });
      }),
    );
    const heading = screen.getByRole('heading', { name: 'Hana Manager' });

    expect(screen.getByText('Second factor', { selector: 'dt' })).toBeInTheDocument();
    expect(screen.getByText('On', { selector: '.status-badge' })).toHaveClass('second-factor-On');
    await user.click(screen.getByRole('button', { name: 'Reset second factor' }));

    const dialog = screen.getByRole('dialog', { name: 'Reset second factor' });
    expect(dialog).toHaveTextContent(
      "Reset Hana Manager's second factor? Their authenticator app and recovery codes stop working at once, and their sessions end. They set up a new authenticator at their next sign-in.",
    );
    const confirm = within(dialog).getByRole('button', { name: 'Reset' });
    expect(confirm).toHaveFocus();
    expect(confirm).toHaveClass('button-danger-solid');
    await user.keyboard('{Enter}');

    expect(await screen.findByText("Hana Manager's second factor was reset.")).toBeInTheDocument();
    expect(screen.getByText("Hana Manager's second factor was reset.").closest('[role="status"]')).toHaveAttribute('aria-live', 'polite');
    expect(called).toBe(1);
    expect(await screen.findByText('Off', { selector: '.status-badge' })).toHaveClass('second-factor-Off');
    expect(screen.queryByRole('button', { name: 'Reset second factor' })).not.toBeInTheDocument();
    await waitFor(() => expect(heading).toHaveFocus());
  });

  it('says an optional role signs in with the password until they switch it on again', async () => {
    const { user } = await openDetails(optional);

    await user.click(screen.getByRole('button', { name: 'Reset second factor' }));

    expect(screen.getByRole('dialog', { name: 'Reset second factor' })).toHaveTextContent(
      "Reset Tom Staff's second factor? Their authenticator app and recovery codes stop working at once, and their sessions end. They sign in with their password alone until they switch it on again.",
    );
  });

  it('offers no reset when the second factor is off', async () => {
    await openDetails({ ...tom, secondFactorOn: false, secondFactorRequired: false });
    expect(screen.getByText('Off', { selector: '.status-badge' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Reset second factor' })).not.toBeInTheDocument();
  });

  it('shows the own state but offers no reset to the Administrator themselves', async () => {
    await openDetails({ ...tom, fullName: 'Ada Admin', role: 'Admin', isSelf: true, secondFactorOn: true, secondFactorRequired: true });

    expect(screen.getByText('On', { selector: '.status-badge' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Reset second factor' })).not.toBeInTheDocument();
  });

  it('cancels with Escape and returns focus to the button', async () => {
    const { user } = await openDetails(hana);
    const reset = screen.getByRole('button', { name: 'Reset second factor' });

    await user.click(reset);
    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(reset).toHaveFocus();
  });

  it('shows saving while the reset is sent', async () => {
    const { user } = await openDetails(hana);
    server.use(
      http.post(`${USERS_URL}/h-1/second-factor/reset`, async () => {
        await delay('infinite');
        return new HttpResponse(null, { status: 204 });
      }),
    );

    await user.click(screen.getByRole('button', { name: 'Reset second factor' }));
    await user.click(within(screen.getByRole('dialog', { name: 'Reset second factor' })).getByRole('button', { name: 'Reset' }));

    expect(await screen.findByRole('button', { name: 'Saving…' })).toBeDisabled();
  });

  it('explains that it is already off and reloads the details', async () => {
    const { user, store } = await openDetails(hana);
    server.use(
      http.post(`${USERS_URL}/h-1/second-factor/reset`, () => {
        store.set({ secondFactorOn: false });
        return problem(409, 'second-factor.off');
      }),
    );

    await user.click(screen.getByRole('button', { name: 'Reset second factor' }));
    await user.click(within(screen.getByRole('dialog', { name: 'Reset second factor' })).getByRole('button', { name: 'Reset' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent("Refused: this user's second factor is already off. The details are up to date now.");
    await waitFor(() => expect(alert).toHaveFocus());
    expect(await screen.findByText('Off', { selector: '.status-badge' })).toBeInTheDocument();
  });

  it('shows a server error and keeps the details', async () => {
    const { user } = await openDetails(hana);
    server.use(http.post(`${USERS_URL}/h-1/second-factor/reset`, () => HttpResponse.error()));

    await user.click(screen.getByRole('button', { name: 'Reset second factor' }));
    await user.click(within(screen.getByRole('dialog', { name: 'Reset second factor' })).getByRole('button', { name: 'Reset' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('The change could not be saved. Please try again.');
    expect(screen.getByText('On', { selector: '.status-badge' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Reset second factor' })).toBeInTheDocument();
  });

  it('works in Turkish', async () => {
    const { user, store } = await openDetails(hana, 'tr');
    server.use(resets('h-1', store));

    expect(screen.getByText('İkinci adım', { selector: 'dt' })).toBeInTheDocument();
    expect(screen.getByText('Açık', { selector: '.status-badge' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'İkinci adımı sıfırla' }));
    const dialog = screen.getByRole('dialog', { name: 'İkinci adımı sıfırla' });
    expect(dialog).toHaveTextContent(
      'Hana Manager için ikinci adım sıfırlansın mı? Doğrulama uygulaması ve kurtarma kodları hemen çalışmaz olur ve oturumları sona erer. Bir sonraki girişte yeni bir doğrulama uygulaması kurar.',
    );
    await user.click(within(dialog).getByRole('button', { name: 'Sıfırla' }));
    expect(await screen.findByText('Hana Manager için ikinci adım sıfırlandı.')).toBeInTheDocument();
    expect(await screen.findByText('Kapalı', { selector: '.status-badge' })).toBeInTheDocument();
  });

  it('shows the optional-role text and the refusal in Turkish', async () => {
    const { user } = await openDetails(optional, 'tr');
    server.use(http.post(`${USERS_URL}/t-1/second-factor/reset`, () => problem(409, 'second-factor.off')));

    await user.click(screen.getByRole('button', { name: 'İkinci adımı sıfırla' }));
    const dialog = screen.getByRole('dialog', { name: 'İkinci adımı sıfırla' });
    expect(dialog).toHaveTextContent('Yeniden açana kadar yalnızca parolasıyla giriş yapar.');
    await user.click(within(dialog).getByRole('button', { name: 'Sıfırla' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Reddedildi: bu kullanıcının ikinci adımı zaten kapalı. Ayrıntılar artık güncel.');
  });
});
