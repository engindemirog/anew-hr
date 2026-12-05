import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { aCriterion, aPosition, aSuggestionRun, hilal, meReturns, mert, positionOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp, renderAppWithRouter } from '../test/renderApp';
import { server } from '../test/server';
import { POSITIONS_URL } from './positionBadges';

const detailsOf = () =>
  Object.fromEntries(
    within(screen.getByRole('region', { name: 'Position details' }))
      .getAllByRole('term')
      .map((term) => [term.textContent, term.nextElementSibling?.textContent]),
  );

const dateTime = (iso: string, language = 'en') => new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso));

describe('Position details (spec 0008, AC-4, AC-6, AC-7, AC-10)', () => {
  it('shows the heading with the business id, the status badge, the details card and the posting text', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: [aPosition({ status: 'Closed', openedAt: '2026-12-04T10:00:00Z', closedAt: '2026-12-05T08:00:00Z' })] }).handlers);
    const { container } = renderApp(undefined, { route: '/positions/p-1' });

    expect(await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 })).toBeInTheDocument();
    expect(screen.getByText('POZ-2026-001', { selector: 'h2 .business-id' })).toBeInTheDocument();
    expect(detailsOf()).toEqual({
      'Position ID': 'POZ-2026-001',
      Unit: 'Engineering',
      'Hiring manager': 'Hilal Hiring',
      Status: 'Closed',
      Created: dateTime('2026-12-04T09:00:00Z'),
      Opened: dateTime('2026-12-04T10:00:00Z'),
      Closed: dateTime('2026-12-05T08:00:00Z'),
    });
    expect(within(screen.getByRole('region', { name: 'Position details' })).getByText('Closed', { selector: '.status-badge' })).toHaveClass('position-status-Closed');
    const posting = within(screen.getByRole('region', { name: 'Posting text' })).getByTestId('posting-text');
    expect(posting.textContent).toBe('We are hiring.\nJoin us.');
    expect(posting).toHaveClass('posting-text');
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('shows markup in the posting text as written, never interpreted, with its line breaks', async () => {
    const text = '<script>alert(1)</script>\n<b>bold?</b>\n\n  indented';
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: [aPosition({ postingText: text })] }).handlers);
    renderApp(undefined, { route: '/positions/p-1' });

    const posting = await screen.findByTestId('posting-text');
    expect(posting.textContent).toBe(text);
    expect(posting.querySelector('b, script')).toBeNull();
    expect(posting).not.toHaveAttribute('lang'); // its language is unknown (BR-12c)
  });

  it('says when there is no posting text yet, and shows "None" and "Not yet" for empty details', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization({ positions: [aPosition({ postingText: '  \n ', hiringManager: null })] }).handlers);
    renderApp(undefined, { route: '/positions/p-1' });

    expect(await screen.findByText('No posting text yet.')).toBeInTheDocument();
    expect(detailsOf()).toMatchObject({ 'Hiring manager': 'None', Opened: 'Not yet', Closed: 'Not yet' });
  });

  it.each([
    ['Draft', ['Edit', 'Open position', 'Close position']],
    ['Open', ['Close position']],
    ['Closed', ['Reopen position']],
  ] as const)('offers HR the actions of a %s position', async (status, actions) => {
    server.use(sessionContinues(), meReturns(mert), ...positionOrganization({ positions: [aPosition({ status })] }).handlers);
    renderApp(undefined, { route: '/positions/p-1' });

    const group = await screen.findByRole('group', { name: 'Actions' });
    expect(Array.from(group.querySelectorAll("a, button"), (a) => a.textContent)).toEqual(actions);
    if (status === 'Draft') expect(within(group).getByRole('link', { name: 'Edit' })).toHaveAttribute('href', '/positions/p-1/edit');
  });

  it('lays the actions out as a left-aligned row inside the actions area, as User details does (VERIFY round 1, L-2)', async () => {
    server.use(sessionContinues(), meReturns(mert), ...positionOrganization({ positions: [aPosition({ status: 'Draft' })] }).handlers);
    renderApp(undefined, { route: '/positions/p-1' });

    const group = await screen.findByRole('group', { name: 'Actions' });
    // .details-actions is a column (spec 0005); the row is a separate .inline-controls inside it, never the same element.
    expect(group).toHaveClass('inline-controls');
    expect(group).not.toHaveClass('details-actions');
    expect(group.parentElement).toHaveClass('details-actions');
  });

  it('shows a hiring manager the details with no action (AC-7)', async () => {
    server.use(sessionContinues(), meReturns(hilal), ...positionOrganization().handlers);
    renderApp(undefined, { route: '/positions/p-1' });

    expect(await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 })).toBeInTheDocument();
    expect(screen.queryByRole('group', { name: 'Actions' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /position/ })).not.toBeInTheDocument();
  });

  it('shows the loading state', async () => {
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.get(`${POSITIONS_URL}/:id`, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );
    renderApp(undefined, { route: '/positions/p-1' });

    expect(await screen.findByText('Loading the position…')).toBeInTheDocument();
  });

  it('shows the not-found state, for an unknown id as for one the person may not see', async () => {
    server.use(sessionContinues(), meReturns(hilal), ...positionOrganization().handlers);
    renderApp(undefined, { route: '/positions/p-404' });

    expect(await screen.findByText('This position does not exist.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to Positions' })).toHaveAttribute('href', '/positions');
  });

  it('shows the error state and retries from the keyboard', async () => {
    server.use(sessionContinues(), meReturns(sena), http.get(`${POSITIONS_URL}/:id`, () => HttpResponse.error()));
    renderApp(undefined, { route: '/positions/p-1' });
    const user = userEvent.setup();

    expect(await screen.findByText('The position could not be loaded.')).toBeInTheDocument();
    server.use(...positionOrganization().handlers);
    screen.getByRole('button', { name: 'Try again' }).focus();
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 })).toBeInTheDocument();
  });

  it('shows the no-permission state', async () => {
    server.use(sessionContinues(), meReturns(sena), http.get(`${POSITIONS_URL}/:id`, () => problem(403, 'auth.forbidden')));
    renderApp(undefined, { route: '/positions/p-1' });

    expect(await screen.findByText('You do not have permission to see positions.')).toBeInTheDocument();
  });

  it('shows the details in Turkish, dates in Turkish', async () => {
    server.use(sessionContinues(), meReturns(sena), ...positionOrganization().handlers);
    const { i18n, container } = renderApp(undefined, { route: '/positions/p-1' });
    await i18n.changeLanguage('tr');

    await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 });
    const card = await screen.findByRole('region', { name: 'Pozisyon bilgileri' });
    expect(within(card).getByText('Taslak')).toHaveClass('position-status-Draft');
    expect(within(card).getByText(dateTime('2026-12-04T09:00:00Z', 'tr'))).toBeInTheDocument();
    expect(Array.from(screen.getByRole("group", { name: "İşlemler" }).querySelectorAll("a, button"), (a) => a.textContent)).toEqual([
      'Düzenle',
      'Pozisyonu aç',
      'Pozisyonu kapat',
    ]);
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('takes the details a criteria change answers, so opening the position afterwards sends the new version (spec 0009)', async () => {
    const organization = positionOrganization({ positions: [aPosition({ version: 50, criteria: [aCriterion({ id: 'c-1', text: 'A' }), aCriterion({ id: 'c-2', text: 'B' })] })] });
    server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
    renderApp(undefined, { route: '/positions/p-1' });
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'Move “B” up' }));
    await waitFor(() => expect(Array.from(document.querySelectorAll('.criterion-text'), (e) => e.textContent)).toEqual(['B', 'A']));
    await user.click(screen.getByRole('button', { name: 'Open position' }));
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Open position' }));

    expect(await screen.findByText('POZ-2026-001 is open.')).toBeInTheDocument();
    expect(organization.requests.map((r) => [r.path, (r.body as { version: number }).version])).toEqual([
      [`${POSITIONS_URL}/p-1/criteria/c-2/move`, 50],
      [`${POSITIONS_URL}/p-1/open`, 51],
    ]);
    // Once open, the criteria are read-only for HR.
    expect(await screen.findByText('Criteria are fixed once the position is open.')).toBeInTheDocument();
  });
});

describe('Position details → Pipeline (spec 0011, User experience, Flow)', () => {
  it.each([
    [mert, 'Open'],
    [mert, 'Closed'],
    [hilal, 'Open'],
    [hilal, 'Closed'],
  ] as const)('offers $role.role the Pipeline beside the heading of a %s position', async (user, status) => {
    server.use(sessionContinues(), meReturns(user), ...positionOrganization({ positions: [aPosition({ status })] }).handlers);
    renderApp(undefined, { route: '/positions/p-1' });

    await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 });
    expect(screen.getByRole('link', { name: 'Pipeline' })).toHaveAttribute('href', '/positions/p-1/pipeline');
  });

  it('offers no pipeline for a draft', async () => {
    server.use(sessionContinues(), meReturns(mert), ...positionOrganization().handlers);
    renderApp(undefined, { route: '/positions/p-1' });

    await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 });
    expect(screen.queryByRole('link', { name: 'Pipeline' })).not.toBeInTheDocument();
  });
});

describe('Position details → Engine suggestions (spec 0014, User experience)', () => {
  it.each([
    [sena, 'Draft', true],
    [mert, 'Draft', true],
    [hilal, 'Draft', false],
    [sena, 'Open', false],
    [mert, 'Closed', false],
  ] as const)('for $role.role on a %s position shows the suggestions card directly below the Criteria card: %s', async (user, status, shown) => {
    const organization = positionOrganization({ positions: [aPosition({ status })], suggestions: { 'p-1': aSuggestionRun() } });
    server.use(sessionContinues(), meReturns(user), ...organization.handlers);
    renderApp(undefined, { route: '/positions/p-1' });

    await screen.findByRole('region', { name: /^Criteria/ });
    if (shown) {
      const card = await screen.findByRole('region', { name: 'Engine suggestions · 3 to review' });
      expect(document.querySelector('.criteria-card')?.nextElementSibling?.nextElementSibling).toBe(card);
    } else {
      expect(screen.queryByRole('region', { name: /^Engine suggestions/ })).not.toBeInTheDocument();
      expect(organization.requests.filter((r) => r.path.includes('criteria-suggestions'))).toEqual([]);
    }
  });
});

describe('Position details → another position on the same screen (spec 0014, review round 1, L-3)', () => {
  it('moving to another position (back or forward) cancels a running request for suggestions and starts the new position afresh', async () => {
    const organization = positionOrganization({
      positions: [aPosition(), aPosition({ id: 'p-2', businessId: 'POZ-2026-002', title: 'Accountant' })],
    });
    let aborted = false;
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.post(`${POSITIONS_URL}/p-1/criteria-suggestions`, async ({ request }) => {
        request.signal.addEventListener('abort', () => {
          aborted = true;
        });
        await delay('infinite');
        return HttpResponse.json({ latest: null });
      }),
      ...organization.handlers,
    );
    const { router } = renderAppWithRouter('/positions/p-1');
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'Suggest from posting' }));
    expect(await screen.findByRole('button', { name: 'Reading the posting… this can take a minute' })).toBeInTheDocument();
    await act(() => router.navigate('/positions/p-2'));

    expect(await screen.findByRole('heading', { name: 'Accountant — POZ-2026-002', level: 2 })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Suggest from posting' })).not.toHaveAttribute('aria-busy');
    expect(screen.queryByRole('button', { name: /Reading the posting/ })).not.toBeInTheDocument();
    await waitFor(() => expect(aborted).toBe(true));
  });
});
