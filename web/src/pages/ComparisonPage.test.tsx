import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import { aMatchRow, anApplication, aPosition, cellsOf, comparisonOrganization, hilal, MATCH_ROWS, meReturns, mert, pipelineOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { ComparisonColumn } from './comparisonApi';
import type { ApplicationDetails } from './pipelineApi';
import { POSITIONS_URL, type PositionDetails } from './positionBadges';

const open = aPosition({ status: 'Open' });
const board: ApplicationDetails[] = [
  anApplication({ id: 'app-1', candidateBusinessId: 'A-0001', appliedAt: '2026-11-20T09:00:00Z' }),
  anApplication({ id: 'app-2', candidateBusinessId: 'A-0002', stage: 'Interview', appliedAt: '2026-11-21T09:00:00Z' }),
  anApplication({ id: 'app-3', candidateBusinessId: 'A-0003', appliedAt: '2026-11-22T09:00:00Z' }),
  anApplication({ id: 'app-4', candidateBusinessId: 'A-0004', stage: 'Offer', appliedAt: '2026-11-23T09:00:00Z' }),
  anApplication({ id: 'app-5', candidateBusinessId: 'A-0005', stage: 'Interview', appliedAt: '2026-11-24T09:00:00Z', archived: true, archivedAt: '2026-12-04T10:00:00Z', archiveReason: 'CandidateWithdrew' }),
];

interface ShowOptions {
  user?: CurrentUser;
  positions?: PositionDetails[];
  applications?: ApplicationDetails[];
  route?: string;
  columns?: Record<string, Partial<ComparisonColumn>>;
  criteria?: Parameters<typeof comparisonOrganization>[0] extends infer O ? (O extends { criteria?: infer C } ? C : never) : never;
  extra?: Parameters<typeof server.use>;
}

function show({ user = sena, positions = [open], applications = board, route = '/positions/p-1/compare', columns = {}, criteria, extra = [] }: ShowOptions = {}) {
  const pipeline = pipelineOrganization({ positions, applications });
  const comparison = comparisonOrganization({ applications, columns, ...(criteria ? { criteria } : {}) });
  server.use(...extra, sessionContinues(), meReturns(user), ...comparison.handlers, ...pipeline.handlers);
  return { ...renderApp(undefined, { route }), comparison };
}

const chooser = () => screen.getByRole('group', { name: 'Choose candidates' });
const box = (businessId: string) => within(chooser()).getByRole('checkbox', { name: new RegExp(`#${businessId}`) });
const table = () => screen.getByRole('table', { name: 'Criteria and candidates' });
const columnHeads = () => within(table()).getAllByRole('columnheader').map((th) => th.textContent);

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('Comparison (spec 0017, AC-1, AC-4, AC-6, AC-7)', () => {
  it.each([sena, mert, hilal])('opens for $role from the Pipeline’s Compare candidates button, in the Screen 2 frame', async (user) => {
    show({ user, route: '/positions/p-1/pipeline' });

    await userEvent.click(await screen.findByRole('link', { name: 'Compare candidates' }));

    expect(await screen.findByRole('heading', { level: 2, name: 'Compare candidates — Backend Developer — POZ-2026-001' })).toBeInTheDocument();
    expect(document.querySelector('.topbar-title')).toHaveTextContent('Hiring pipeline');
    expect(screen.getByRole('link', { name: 'Back to pipeline' })).toHaveAttribute('href', '/positions/p-1/pipeline');
    expect(screen.getByText(/^Side by side, not ranked\./)).toBeInTheDocument();
    expect(chooser()).toHaveAccessibleDescription(/Pick 2 to 4\. 0 of 4 chosen\./);
    expect(within(chooser()).getAllByRole('checkbox').map((b) => b.closest('label')?.textContent)).toEqual([
      '#A-0001 · [Masked profile] · Screening',
      '#A-0002 · [Masked profile] · Interview',
      '#A-0003 · [Masked profile] · Screening',
      '#A-0004 · [Masked profile] · Offer',
      '#A-0005 · [Masked profile] · Interview Archived',
    ]);
    expect(screen.getByText('Pick at least two candidates to compare.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('shows the grid for two, then four chosen (one archived), in the order the applications were added whatever the order ticked, and keeps the choice in the address', async () => {
    const { comparison } = show();

    await userEvent.click(await screen.findByRole('checkbox', { name: /#A-0003/ }));
    await userEvent.click(box('A-0001'));
    await waitFor(() => expect(columnHeads()).toEqual(['Criterion', '#A-0001', '#A-0003']));
    await userEvent.click(box('A-0005'));
    await userEvent.click(box('A-0002'));

    await waitFor(() => expect(columnHeads()).toEqual(['Criterion', '#A-0001', '#A-0002', '#A-0003', '#A-0005']));
    expect(comparison.requests.at(-1)).toEqual(['app-1', 'app-2', 'app-3', 'app-5']);
    expect(chooser()).toHaveAccessibleDescription(/4 of 4 chosen\./);
    expect(within(table()).getAllByRole('rowheader').map((th) => th.textContent)).toEqual([
      '5+ years of backend development in C# Must-have',
      'Kubernetes in production Must-have',
      'React experience Nice-to-have',
    ]);
    const heads = [...table().querySelectorAll('.comparison-details-row .comparison-head')];
    expect(heads[3]).toHaveTextContent('[Masked profile]InterviewArchived1/3 met · 1 uncertainOpen application');
    expect(within(heads[3] as HTMLElement).getByRole('link', { name: 'Open application #A-0005' })).toHaveAttribute('href', '/applications/app-5');
  });

  it('shows the same grid after a reload from the address', async () => {
    const { comparison } = show({ route: '/positions/p-1/compare?applications=app-4&applications=app-2' });

    await waitFor(() => expect(columnHeads()).toEqual(['Criterion', '#A-0002', '#A-0004']));
    expect(comparison.requests).toEqual([['app-4', 'app-2']]);
    expect(box('A-0002')).toBeChecked();
    expect(box('A-0004')).toBeChecked();
    expect(box('A-0001')).not.toBeChecked();
  });

  it('refuses a fifth tick with its message, announced, and leaves the box unticked', async () => {
    show({ route: '/positions/p-1/compare?applications=app-1&applications=app-2&applications=app-3&applications=app-4' });
    await waitFor(() => expect(columnHeads()).toHaveLength(5));

    await userEvent.click(box('A-0005'));

    expect(box('A-0005')).not.toBeChecked();
    const status = within(chooser()).getByRole('status');
    expect(status).toHaveTextContent('Compare up to 4 candidates at a time.');
    expect(columnHeads()).toHaveLength(5);

    await userEvent.click(box('A-0004'));
    await waitFor(() => expect(columnHeads()).toHaveLength(4));
    expect(within(chooser()).queryByText('Compare up to 4 candidates at a time.')).not.toBeInTheDocument();
  });

  it('shows the pick hint again with fewer than two chosen', async () => {
    show({ route: '/positions/p-1/compare?applications=app-1&applications=app-2' });
    await waitFor(() => expect(columnHeads()).toHaveLength(3));

    await userEvent.click(box('A-0002'));

    expect(await screen.findByText('Pick at least two candidates to compare.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(chooser()).toHaveAccessibleDescription(/1 of 4 chosen\./);
  });

  it.each([
    ['an unknown application', '?applications=app-1&applications=app-99'],
    ['one named twice', '?applications=app-1&applications=app-1'],
    ['more than four', '?applications=app-1&applications=app-2&applications=app-3&applications=app-4&applications=app-5'],
  ])('clears an address naming %s, with its message, and asks nothing', async (_, search) => {
    const { comparison } = show({ route: `/positions/p-1/compare${search}` });

    expect(await screen.findByText('Some candidates in the address could not be shown. Pick again.')).toBeInTheDocument();
    expect(within(chooser()).getAllByRole('checkbox').filter((b) => (b as HTMLInputElement).checked)).toEqual([]);
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(comparison.requests).toEqual([]);

    await userEvent.click(box('A-0001'));
    expect(screen.queryByText('Some candidates in the address could not be shown. Pick again.')).not.toBeInTheDocument();
  });

  it('clears the choice with the same message when the server does not find one of them (another position’s, or gone meanwhile)', async () => {
    show({ extra: [http.get(`${POSITIONS_URL}/:id/comparison`, () => problem(404, 'not-found'))], route: '/positions/p-1/compare?applications=app-1&applications=app-2' });

    expect(await screen.findByText('Some candidates in the address could not be shown. Pick again.')).toBeInTheDocument();
    expect(box('A-0001')).not.toBeChecked();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('says a position with fewer than two applications has nothing to compare', async () => {
    show({ applications: [board[0]] });

    expect(await screen.findByText('This position has fewer than two applications to compare.')).toBeInTheDocument();
    expect(screen.queryByRole('group', { name: 'Choose candidates' })).not.toBeInTheDocument();
  });

  it('says a position with no criteria has nothing to compare and draws no grid', async () => {
    show({ criteria: [], columns: { 'app-1': { cells: [] }, 'app-2': { cells: [] } }, route: '/positions/p-1/compare?applications=app-1&applications=app-2' });

    expect(await screen.findByText('This position has no criteria to compare.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it.each([
    [404, 'not-found', 'This position was not found.'],
    [403, 'auth.forbidden', 'You do not have permission to compare candidates.'],
  ])('shows the %s state', async (status, code, text) => {
    show({ extra: [http.get(`${POSITIONS_URL}/:id/pipeline`, () => problem(status, code))] });

    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(screen.queryByRole('group', { name: 'Choose candidates' })).not.toBeInTheDocument();
  });

  it('retries a comparison that could not be loaded', async () => {
    let fail = true;
    show({
      extra: [http.get(`${POSITIONS_URL}/:id/comparison`, () => (fail ? problem(500, 'server-error') : undefined))],
      route: '/positions/p-1/compare?applications=app-1&applications=app-2',
    });

    expect(await screen.findByText('The comparison could not be loaded.')).toBeInTheDocument();
    fail = false;
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    await waitFor(() => expect(columnHeads()).toHaveLength(3));
  });

  it('ranks nothing: the notice stands before the grid, there is no sort, filter or total, and the only links lead to Application screens and the Pipeline', async () => {
    const { container } = show({ route: '/positions/p-1/compare?applications=app-1&applications=app-2&applications=app-3' });
    await waitFor(() => expect(columnHeads()).toHaveLength(4));

    const notice = screen.getByText(/^Side by side, not ranked\./);
    expect(notice.compareDocumentPosition(table()) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    const main = container.querySelector('.comparison-page') as HTMLElement;
    expect(within(main).queryByRole('combobox')).not.toBeInTheDocument();
    expect(within(main).queryByRole('listbox')).not.toBeInTheDocument();
    expect(within(main).getAllByRole('button').every((b) => /^(Show|Hide) evidence/.test(b.getAttribute('aria-label') ?? ''))).toBe(true);
    expect(within(main).getAllByRole('link').map((a) => a.getAttribute('href'))).toEqual(['/positions/p-1/pipeline', '/applications/app-1', '/applications/app-2', '/applications/app-3']);
    expect(table().textContent).not.toMatch(/total|rank|score|best|%/i);
    expect(main.querySelectorAll('[aria-sort], [aria-selected], .highlight')).toHaveLength(0);
  });

  it('shows the Hiring Manager the same grid as HR', async () => {
    show({ user: hilal, route: '/positions/p-1/compare?applications=app-1&applications=app-2' });

    await waitFor(() => expect(columnHeads()).toEqual(['Criterion', '#A-0001', '#A-0002']));
    await userEvent.click(within(table()).getAllByRole('button', { name: /^Show evidence: 5\+ years/ })[0]);
    expect(within(table()).getByText('“Backend developer, C# and .NET (2018 – 2024)”')).toBeInTheDocument();
  });

  it('shows every text in Turkish, and no raw key or missing key in either language', async () => {
    const human = cellsOf(MATCH_ROWS.map((row, i) => (i === 0 ? aMatchRow({ ...row, humanVerdict: { verdict: 'NotMet', note: 'Mülakatta doğrulanamadı.', actorName: 'Mert Manager', at: '2026-12-05T09:45:00Z' } }) : row)));
    const { i18n, container, missingKeys } = show({
      columns: { 'app-2': { cells: human, earlierEngineVersion: true }, 'app-3': { state: 'NotAssessed', summary: null, cells: [] } },
      route: '/positions/p-1/compare?applications=app-1&applications=app-2&applications=app-3',
    });
    await waitFor(() => expect(columnHeads()).toHaveLength(4));
    expect(rawKeysIn(container)).toEqual([]);

    await i18n.changeLanguage('tr');

    expect(await screen.findByRole('heading', { level: 2, name: 'Adayları karşılaştır — Backend Developer — POZ-2026-001' })).toBeInTheDocument();
    expect(screen.getByText(/^Yan yana, sıralama yok\./)).toBeInTheDocument();
    const grid = screen.getByRole('table', { name: 'Kriterler ve adaylar' });
    expect(within(grid).getAllByRole('columnheader')[0]).toHaveTextContent('Kriter');
    expect(within(grid).getByText('Henüz değerlendirilmedi.')).toBeInTheDocument();
    expect(within(grid).getByText('Daha eski bir motor sürümüyle yapıldı')).toBeInTheDocument();
    expect(within(grid).getByText('insan kararı')).toBeInTheDocument();
    expect(within(grid).getAllByText('1/3 karşılanıyor')).toHaveLength(2);
    await userEvent.click(within(grid).getAllByRole('button', { name: /^Kanıtı göster: 5\+ years/ })[1]);
    expect(within(grid).getByText('Motor:')).toBeInTheDocument();
    expect(screen.getByRole('group', { name: 'Adayları seçin' })).toHaveAccessibleDescription(/2 ile 4 arasında seçin\. 4 adaydan 3 tanesi seçildi\./);
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });

  it('shows one card per criterion below 768 px, and the table from 768 px', async () => {
    vi.stubGlobal('matchMedia', (query: string) => ({ matches: false, media: query, addEventListener: () => undefined, removeEventListener: () => undefined }));
    show({ route: '/positions/p-1/compare?applications=app-1&applications=app-2' });

    expect(await screen.findByRole('list', { name: 'Kubernetes in production' })).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Chosen candidates' })).toBeInTheDocument();
  });
});
