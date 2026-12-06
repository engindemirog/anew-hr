import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import { ada, anApplication, aPosition, hilal, meReturns, mert, pipelineOrganization, problem, sam, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { ApplicationDetails } from './pipelineApi';
import { POSITIONS_URL, type PositionDetails } from './positionBadges';

const open = aPosition({ status: 'Open' });
const board: ApplicationDetails[] = [
  anApplication({ id: 'app-1', candidateBusinessId: 'A-0001', appliedAt: '2026-11-20T09:00:00Z', inStageSince: '2026-11-20T09:00:00Z' }),
  anApplication({ id: 'app-2', candidateBusinessId: 'A-0002', stage: 'Interview', appliedAt: '2026-11-21T09:00:00Z', inStageSince: '2026-12-02T09:00:00Z' }),
  anApplication({ id: 'app-3', candidateBusinessId: 'A-0003', appliedAt: '2026-11-22T09:00:00Z', inStageSince: '2026-11-22T09:00:00Z' }),
  anApplication({ id: 'app-4', candidateBusinessId: 'A-0004', stage: 'Offer', appliedAt: '2026-11-23T09:00:00Z', inStageSince: '2026-12-03T09:00:00Z' }),
  anApplication({ id: 'app-5', candidateBusinessId: 'A-0005', stage: 'Interview', archived: true, archivedAt: '2026-12-04T10:00:00Z', archiveReason: 'CandidateWithdrew' }),
];

function show({ user = sena as CurrentUser, positions = [open] as PositionDetails[], applications = board, route = '/positions/p-1/pipeline', extra = [] as Parameters<typeof server.use> } = {}) {
  const organization = pipelineOrganization({ positions, applications });
  server.use(...extra, sessionContinues(), meReturns(user), ...organization.handlers);
  return { ...renderApp(undefined, { route }), organization };
}

const column = (name: RegExp | string) => screen.getByRole('region', { name });

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Pipeline (spec 0011, AC-6, AC-7, AC-9, AC-10)', () => {
  it.each([sena, mert, hilal])('shows $role the position heading, sub-line and four stage columns with their counts and masked cards', async (user) => {
    show({ user });

    expect(await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 })).toBeInTheDocument();
    expect(screen.getByText('5 applications · masked first screening · Open')).toBeInTheDocument();
    expect(column('Screening, 2 applications')).toBeInTheDocument();
    expect(column('Interview, 1 application')).toBeInTheDocument();
    expect(column('Offer, 1 application')).toBeInTheDocument();
    expect(column('Outcome, 0 applications')).toBeInTheDocument();
    expect(document.querySelector('.topbar-title')).toHaveTextContent('Hiring pipeline');
    expect(screen.queryByText(/Ayşe|@/)).not.toBeInTheDocument();
  });

  it('draws each card as brief Screen 2: violet monospace id, [Masked profile] in bold, the two dates, oldest application first', async () => {
    show();

    const screening = await screen.findByRole('region', { name: 'Screening, 2 applications' });
    const links = within(screening).getAllByRole('link');
    expect(links.map((link) => [link.getAttribute('aria-label'), link.getAttribute('href')])).toEqual([
      ['Application #A-0001, Screening', '/applications/app-1'],
      ['Application #A-0003, Screening', '/applications/app-3'],
    ]);
    expect(links[0].textContent).toBe('#A-0001[Masked profile]Applied Nov 20, 2026In stage since Nov 20, 2026');
    expect(within(links[0]).getByText('#A-0001')).toHaveClass('masked-id');
    expect(within(links[0]).getByText('[Masked profile]').tagName).toBe('STRONG');
    expect(within(column('Interview, 1 application')).getByRole('link').textContent).toBe('#A-0002[Masked profile]Applied Nov 21, 2026In stage since Dec 2, 2026');
  });

  it('says None in a column with no card, and does not drag: a card is only a link', async () => {
    show();

    const outcome = await screen.findByRole('region', { name: 'Outcome, 0 applications' });
    expect(within(outcome).getByText('None')).toBeInTheDocument();
    expect(document.querySelector('[draggable="true"]')).toBeNull();
  });

  it('lists the archived applications apart, collapsed, with their stage, reason and date; they leave the columns', async () => {
    show();
    const user = userEvent.setup();

    const summary = await screen.findByText('Archived (1)');
    const details = summary.closest('details')!;
    expect(details).not.toHaveAttribute('open');
    await user.click(summary);
    expect(details).toHaveAttribute('open');
    const link = within(details).getByRole('link', { name: 'Application #A-0005, archived from Interview' });
    expect(link).toHaveAttribute('href', '/applications/app-5');
    expect(link.textContent).toBe('#A-0005[Masked profile]InterviewCandidate withdrewArchived Dec 4, 2026');
    expect(within(link).getByText('Candidate withdrew')).toHaveClass('status-badge', 'archive-reason-badge');
    expect(within(column('Interview, 1 application')).queryByText('#A-0005')).not.toBeInTheDocument();
  });

  it('shows no archived list when none is archived', async () => {
    show({ applications: board.slice(0, 4) });

    expect(await screen.findByRole('region', { name: 'Screening, 2 applications' })).toBeInTheDocument();
    expect(screen.queryByText(/^Archived/)).not.toBeInTheDocument();
  });

  it('shows the notice strip with the lock', async () => {
    show();

    const notice = await screen.findByText('Identity stays hidden until an unmask is approved. Every move records its reason, every archive a written rationale; no candidate is removed silently.');
    expect(notice.parentElement).toHaveClass('pipeline-notice');
    expect(notice.parentElement!.querySelector('svg[aria-hidden="true"]')).not.toBeNull();
  });

  it('says there is no application yet, with the way back to the position', async () => {
    show({ applications: [] });

    expect(await screen.findByText('No applications yet.')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: /Screening/ })).not.toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: 'Back to the position' }).at(-1)).toHaveAttribute('href', '/positions/p-1');
  });

  it('says the pipeline opens once a draft is open, with the way back', async () => {
    show({ positions: [aPosition({ status: 'Draft' })], applications: [] });

    expect(await screen.findByText('The pipeline opens once the position is open.')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: /Screening/ })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Position')).not.toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: 'Back to the position' }).at(-1)).toHaveAttribute('href', '/positions/p-1');
  });

  it('works for an application of a Closed position', async () => {
    show({ positions: [aPosition({ status: 'Closed' })] });

    expect(await screen.findByText('5 applications · masked first screening · Closed')).toBeInTheDocument();
    expect(column('Screening, 2 applications')).toBeInTheDocument();
  });

  it('switches positions with the picker, which offers the Open and Closed ones only', async () => {
    const other = aPosition({ id: 'p-2', businessId: 'POZ-2026-002', title: 'Data Analyst', status: 'Closed' });
    const draft = aPosition({ id: 'p-3', businessId: 'POZ-2026-003', title: 'Designer', status: 'Draft' });
    show({ positions: [open, other, draft], applications: [...board, anApplication({ id: 'app-9', candidateBusinessId: 'A-0009', positionId: 'p-2', stage: 'Outcome' })] });
    const user = userEvent.setup();

    const picker = await screen.findByLabelText('Position:');
    await waitFor(() => expect(within(picker).getAllByRole('option').map((o) => o.textContent)).toEqual(['POZ-2026-001 — Backend Developer', 'POZ-2026-002 — Data Analyst']));
    expect(picker).toHaveValue('p-1');
    await user.selectOptions(picker, 'p-2');

    expect(await screen.findByRole('heading', { name: 'Data Analyst — POZ-2026-002', level: 2 })).toBeInTheDocument();
    expect(column('Outcome, 1 application')).toBeInTheDocument();
    expect(screen.getByLabelText('Position:')).toHaveValue('p-2');
  });

  it('does not carry a bulk move’s result to another position chosen with the picker (spec 0020, review round 1, L-2)', async () => {
    const other = aPosition({ id: 'p-2', businessId: 'POZ-2026-002', title: 'Data Analyst', status: 'Closed' });
    show({ positions: [open, other], applications: [...board, anApplication({ id: 'app-9', candidateBusinessId: 'A-0009', positionId: 'p-2', stage: 'Outcome' })] });
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'Move several from Screening' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getAllByRole('checkbox')[0]);
    await user.click(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' }));
    await user.click(within(dialog).getByRole('button', { name: 'Move 1 application' }));
    expect(await screen.findByText('1 application moved to Interview.')).toBeInTheDocument();

    const picker = screen.getByLabelText('Position:');
    await waitFor(() => expect(within(picker).getAllByRole('option')).toHaveLength(2));
    await user.selectOptions(picker, 'p-2');

    expect(await screen.findByRole('heading', { name: 'Data Analyst — POZ-2026-002', level: 2 })).toBeInTheDocument();
    expect(screen.queryByText('1 application moved to Interview.')).not.toBeInTheDocument();
  });

  it('keeps the board when the positions for the picker cannot be loaded', async () => {
    show({ extra: [http.get(POSITIONS_URL, () => HttpResponse.error())] });

    expect(await screen.findByRole('region', { name: 'Screening, 2 applications' })).toBeInTheDocument();
    expect(screen.getByLabelText('Position:')).toHaveValue('p-1');
  });

  it('shows the loading state', async () => {
    show({
      extra: [
        http.get(`${POSITIONS_URL}/:id/pipeline`, async () => {
          await delay('infinite');
          return HttpResponse.json({});
        }),
      ],
    });

    expect(await screen.findByText('Loading the pipeline…')).toBeInTheDocument();
  });

  it('shows not found for an unknown position, as for one a hiring manager may not see', async () => {
    show({ user: hilal, route: '/positions/p-404/pipeline' });

    expect(await screen.findByText('This position was not found.')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: /Screening/ })).not.toBeInTheDocument();
  });

  it.each([ada, sam])('shows $role the no-permission state', async (user) => {
    show({ user, extra: [http.get(`${POSITIONS_URL}/:id/pipeline`, () => problem(403, 'forbidden'))] });

    expect(await screen.findByText('You do not have permission to see the pipeline.')).toBeInTheDocument();
  });

  it('shows the error state and retries from the keyboard', async () => {
    show({ extra: [http.get(`${POSITIONS_URL}/:id/pipeline`, () => HttpResponse.error(), { once: true })] });
    const user = userEvent.setup();

    expect(await screen.findByText('The pipeline could not be loaded.')).toBeInTheDocument();
    screen.getByRole('button', { name: 'Try again' }).focus();
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('region', { name: 'Screening, 2 applications' })).toBeInTheDocument();
    expect(screen.queryByText('The pipeline could not be loaded.')).not.toBeInTheDocument();
  });

  it('works in Turkish', async () => {
    const { i18n, container, missingKeys } = show();
    await i18n.changeLanguage('tr');

    expect(await screen.findByRole('region', { name: 'Ön değerlendirme, 2 başvuru' })).toBeInTheDocument();
    expect(screen.getByText('5 başvuru · maskeli ilk değerlendirme · Açık')).toBeInTheDocument();
    expect(screen.getByText('Arşivlenenler (1)')).toBeInTheDocument();
    expect(screen.getAllByText('[Maskeli profil]')).toHaveLength(5);
    expect(document.querySelector('.topbar-title')).toHaveTextContent('İşe Alım Hattı');
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });

  it('says "1 application" for one, in the sub-line and a column, and Turkish keeps its one form (review round 1, L-2)', async () => {
    const { i18n, missingKeys } = show({ applications: [anApplication({ id: 'app-1', candidateBusinessId: 'A-0001', stage: 'Interview' })] });

    expect(await screen.findByText('1 application · masked first screening · Open')).toBeInTheDocument();
    expect(column('Interview, 1 application')).toBeInTheDocument();
    expect(column('Screening, 0 applications')).toBeInTheDocument();

    await i18n.changeLanguage('tr');
    expect(await screen.findByText('1 başvuru · maskeli ilk değerlendirme · Açık')).toBeInTheDocument();
    expect(column('Mülakat, 1 başvuru')).toBeInTheDocument();
    expect(column('Ön değerlendirme, 0 başvuru')).toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });

  // Spec 0017, AC-5: the Compare candidates button, for everyone who sees the board, once there are two applications.
  it.each([sena, mert, hilal])('offers $role Compare candidates beside the position picker', async (user) => {
    show({ user });

    const link = await screen.findByRole('link', { name: 'Compare candidates' });

    expect(link).toHaveAttribute('href', '/positions/p-1/compare');
    expect(link).toHaveClass('button-secondary');
    expect(link.closest('.pipeline-toolbar')).not.toBeNull();
  });

  it('offers no comparison with fewer than two applications', async () => {
    show({ applications: [board[0]] });

    expect(await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Compare candidates' })).not.toBeInTheDocument();
  });
});
