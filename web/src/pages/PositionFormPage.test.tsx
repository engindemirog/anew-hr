import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { aPosition, hilal, HILAL, meReturns, OYA, positionOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { POSITIONS_URL } from './positionBadges';

const units = [aPosition({ id: 'p-2', unit: 'Data' }), aPosition({ id: 'p-1', unit: 'Engineering' }), aPosition({ id: 'p-3', unit: 'Data' })];

async function fillNew(user: ReturnType<typeof userEvent.setup>, { title = 'Backend Developer', unit = 'Engineering', postingText = 'We are hiring.' } = {}) {
  await user.type(await screen.findByLabelText('Title'), title);
  await user.type(screen.getByLabelText('Unit'), unit);
  if (postingText) await user.type(screen.getByLabelText('Posting text'), postingText);
}

describe('New position (spec 0008, AC-1, AC-3, AC-10)', () => {
  it('labels every field, suggests the units already used, and lists the active hiring managers by name or None', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: units }).handlers);
    const { container } = renderApp(undefined, { route: '/positions/new' });

    expect(await screen.findByRole('heading', { name: 'New position', level: 2 })).toBeInTheDocument();
    const unit = await screen.findByLabelText('Unit');
    const list = container.querySelector(`datalist#${unit.getAttribute('list')}`);
    expect(Array.from(list?.querySelectorAll('option') ?? []).map((o) => o.getAttribute('value'))).toEqual(['Data', 'Engineering']);
    const picker = await screen.findByLabelText('Hiring manager');
    await waitFor(() => expect(within(picker).getAllByRole('option').map((o) => o.textContent)).toEqual(['None', 'Hilal Hiring', 'Oya Other']));
    expect(picker).toHaveValue('');
    expect(screen.getByLabelText('Posting text').tagName).toBe('TEXTAREA');
    expect(screen.getByLabelText('Title')).toHaveAccessibleDescription('');
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('saves a draft from the keyboard and shows the new position with its business id', async () => {
    const organization = positionOrganization({ positions: [] });
    server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
    renderApp(undefined, { route: '/positions/new' });
    const user = userEvent.setup();

    await fillNew(user, { title: ' Backend Developer ', postingText: 'Line one{Enter}<b>Line two</b>' });
    await user.selectOptions(await screen.findByLabelText('Hiring manager'), 'Hilal Hiring');
    screen.getByRole('button', { name: 'Save draft' }).focus();
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 })).toBeInTheDocument();
    expect(organization.requests[0].body).toEqual({ title: ' Backend Developer ', unit: 'Engineering', hiringManagerId: HILAL.id, postingText: 'Line one\n<b>Line two</b>' });
  });

  it('sends no hiring manager when None is chosen', async () => {
    const organization = positionOrganization({ positions: [] });
    server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
    renderApp(undefined, { route: '/positions/new' });
    const user = userEvent.setup();

    await fillNew(user);
    await user.click(screen.getByRole('button', { name: 'Save draft' }));

    await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 });
    expect(organization.requests[0].body).toMatchObject({ hiringManagerId: null });
  });

  it('shows each refusal at its field, tied to it, and focuses the first refused field', async () => {
    server.use(...positionOrganization({ positions: [] }).handlers); // the refusal below goes in front of it
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.post(POSITIONS_URL, () =>
        problem(400, 'validation', { title: ['validation.too-long'], unit: ['validation.required'], postingText: ['validation.too-long'] }),
      ),
    );
    renderApp(undefined, { route: '/positions/new' });
    const user = userEvent.setup();

    await fillNew(user);
    await user.click(screen.getByRole('button', { name: 'Save draft' }));

    const title = screen.getByLabelText('Title');
    await waitFor(() => expect(title).toHaveAttribute('aria-invalid', 'true'));
    expect(title).toHaveAccessibleDescription('This is too long: at most 150 characters.');
    expect(screen.getByLabelText('Unit')).toHaveAccessibleDescription(expect.stringContaining('This field is required.'));
    expect(screen.getByLabelText('Posting text')).toHaveAccessibleDescription(expect.stringContaining('This is too long: at most 20,000 characters.'));
    await waitFor(() => expect(title).toHaveFocus());
  });

  it('shows an ineligible hiring manager at the picker', async () => {
    server.use(...positionOrganization({ positions: [] }).handlers); // the refusal below goes in front of it
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.post(POSITIONS_URL, () => problem(409, 'positions.hiring-manager-invalid')),
    );
    renderApp(undefined, { route: '/positions/new' });
    const user = userEvent.setup();

    await fillNew(user);
    await user.selectOptions(await screen.findByLabelText('Hiring manager'), 'Oya Other');
    await user.click(screen.getByRole('button', { name: 'Save draft' }));

    const picker = screen.getByLabelText('Hiring manager');
    await waitFor(() => expect(picker).toHaveAttribute('aria-invalid', 'true'));
    expect(picker).toHaveAccessibleDescription(expect.stringContaining('Pick an active hiring manager or None.'));
    await waitFor(() => expect(picker).toHaveFocus());
  });

  it('shows the saving state', async () => {
    server.use(...positionOrganization({ positions: [] }).handlers); // the refusal below goes in front of it
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.post(POSITIONS_URL, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );
    renderApp(undefined, { route: '/positions/new' });
    const user = userEvent.setup();

    await fillNew(user);
    await user.click(screen.getByRole('button', { name: 'Save draft' }));

    const saving = await screen.findByRole('button', { name: 'Saving…' });
    expect(saving).toHaveAttribute('aria-busy', 'true');
    expect(saving).toBeDisabled();
  });

  it('announces a server error and keeps what was typed', async () => {
    server.use(...positionOrganization({ positions: [] }).handlers);
    server.use(sessionContinues(), meReturns(sena), http.post(POSITIONS_URL, () => HttpResponse.error()));
    renderApp(undefined, { route: '/positions/new' });
    const user = userEvent.setup();

    await fillNew(user);
    await user.click(screen.getByRole('button', { name: 'Save draft' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('The position could not be saved. Please try again.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(screen.getByLabelText('Title')).toHaveValue('Backend Developer');
  });

  it('shows the no-permission state to a hiring manager', async () => {
    server.use(...positionOrganization().handlers);
    server.use(sessionContinues(), meReturns(hilal), http.get(`${POSITIONS_URL}/hiring-managers`, () => problem(403, 'auth.forbidden')));
    renderApp(undefined, { route: '/positions/new' });

    expect(await screen.findByText('You do not have permission to change positions.')).toBeInTheDocument();
    expect(screen.queryByLabelText('Title')).not.toBeInTheDocument();
  });

  it('shows the form in Turkish', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization().handlers);
    const { i18n, container } = renderApp(undefined, { route: '/positions/new' });
    await i18n.changeLanguage('tr');

    expect(await screen.findByRole('heading', { name: 'Yeni pozisyon', level: 2 })).toBeInTheDocument();
    for (const label of ['Başlık', 'Birim', 'İşe alım yöneticisi', 'İlan metni']) expect(await screen.findByLabelText(label)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Taslağı kaydet' })).toBeInTheDocument();
    await waitFor(() => expect(within(screen.getByLabelText('İşe alım yöneticisi')).getAllByRole('option')[0]).toHaveTextContent('Yok'));
    expect(rawKeysIn(container)).toEqual([]);
  });
});

describe('Edit position (spec 0008, AC-5, AC-10)', () => {
  it('loads the draft into the form and saves it with the version it was loaded with', async () => {
    const organization = positionOrganization({ positions: [aPosition({ postingText: '<script>alert(1)</script>\nLine two', version: 7 })] });
    server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
    renderApp(undefined, { route: '/positions/p-1/edit' });
    const user = userEvent.setup();

    expect(await screen.findByRole('heading', { name: 'Edit POZ-2026-001', level: 2 })).toBeInTheDocument();
    expect(await screen.findByLabelText('Title')).toHaveValue('Backend Developer');
    expect(screen.getByLabelText('Unit')).toHaveValue('Engineering');
    expect(screen.getByLabelText('Posting text')).toHaveValue('<script>alert(1)</script>\nLine two');
    await waitFor(() => expect(screen.getByLabelText('Hiring manager')).toHaveValue(HILAL.id));

    await user.clear(screen.getByLabelText('Title'));
    await user.type(screen.getByLabelText('Title'), 'Data Engineer');
    await user.selectOptions(screen.getByLabelText('Hiring manager'), 'None');
    await user.click(screen.getByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('heading', { name: 'Data Engineer — POZ-2026-001', level: 2 })).toBeInTheDocument();
    expect(organization.requests[0]).toEqual({
      method: 'PUT',
      path: `${POSITIONS_URL}/p-1`,
      body: { title: 'Data Engineer', unit: 'Engineering', hiringManagerId: null, postingText: '<script>alert(1)</script>\nLine two', version: 7 },
    });
  });

  it('keeps naming a hiring manager who left the role, and says so', async () => {
    const former = { id: 'hm-9', fullName: 'Fikret Former' };
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: [aPosition({ hiringManager: former })], hiringManagers: [HILAL, OYA] }).handlers);
    renderApp(undefined, { route: '/positions/p-1/edit' });

    const picker = await screen.findByLabelText('Hiring manager');
    await waitFor(() => expect(picker).toHaveValue(former.id));
    expect(within(picker).getAllByRole('option').map((o) => o.textContent)).toEqual(['None', 'Hilal Hiring', 'Oya Other', 'Fikret Former (no longer a hiring manager)']);
  });

  it('refuses a save based on an outdated view, says so, and reloads on request', async () => {
    const organization = positionOrganization();
    server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
    renderApp(undefined, { route: '/positions/p-1/edit' });
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText('Title'), ' (senior)');
    server.use(http.put(`${POSITIONS_URL}/:id`, () => problem(409, 'positions.changed')));

    await user.click(screen.getByRole('button', { name: 'Save' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Someone else changed this position since you opened it. Your changes are not saved. Reload to see the current version.');
    await waitFor(() => expect(alert).toHaveFocus());
    await user.click(screen.getByRole('button', { name: 'Reload' }));
    await waitFor(() => expect(screen.getByLabelText('Title')).toHaveValue('Backend Developer'));
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('shows the not-found state for an unknown or invisible position', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization().handlers);
    renderApp(undefined, { route: '/positions/p-404/edit' });

    expect(await screen.findByText('This position does not exist.')).toBeInTheDocument();
    expect(screen.queryByLabelText('Title')).not.toBeInTheDocument();
  });

  it('shows that a position that is no longer a draft cannot be edited', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: [aPosition({ status: 'Open' })] }).handlers);
    renderApp(undefined, { route: '/positions/p-1/edit' });

    expect(await screen.findByText('This position is no longer a draft and cannot be edited.')).toBeInTheDocument();
    expect(screen.queryByLabelText('Title')).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to the position' })).toHaveAttribute('href', '/positions/p-1');
  });

  it('shows a save refused because the position stopped being a draft', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization().handlers);
    renderApp(undefined, { route: '/positions/p-1/edit' });
    const user = userEvent.setup();
    await screen.findByLabelText('Title');
    server.use(http.put(`${POSITIONS_URL}/:id`, () => problem(409, 'positions.not-draft')));

    await user.click(screen.getByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('This position is no longer a draft and cannot be edited.');
  });

  it('shows the edit form in Turkish', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization().handlers);
    const { i18n } = renderApp(undefined, { route: '/positions/p-1/edit' });
    await i18n.changeLanguage('tr');

    expect(await screen.findByRole('heading', { name: 'POZ-2026-001 düzenle', level: 2 })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeInTheDocument();
  });
});
