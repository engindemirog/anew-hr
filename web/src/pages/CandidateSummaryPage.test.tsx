import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import {
  aFinding,
  aKit,
  anApplication,
  aSummary,
  hilal,
  kitOrganization,
  meReturns,
  mert,
  pipelineOrganization,
  problem,
  sena,
  sessionContinues,
  SUMMARY_BLOCKS,
  SUMMARY_INTERVIEWS,
  summaryOrganization,
} from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { ScorecardView } from './kitApi';
import type { CandidateSummary } from './summaryApi';

const HILAL_CARD: ScorecardView = {
  id: 'sc-hilal',
  applicationId: 'app-1',
  candidateBusinessId: 'A-0001',
  author: 'Hilal Hiring',
  mine: false,
  interviewDate: '2026-12-04',
  submittedAt: '2026-12-04T15:00:00Z',
  blocks: [{ criterionId: 'c-1', place: 1, criterionText: '5+ years of backend development in C#', criterionType: 'Required', finding: 'NotMet', note: 'Could not name a production service they owned.' }],
};

interface ShowOptions {
  user?: CurrentUser;
  route?: string;
  summary?: CandidateSummary | Response | (() => Response);
}

function show({ user = sena, route = '/applications/app-1/summary', summary = aSummary() }: ShowOptions = {}) {
  const pipeline = pipelineOrganization({ applications: [anApplication({ stage: 'Interview' })] });
  const summaries = summaryOrganization({ summaries: { 'app-1': summary } });
  const kits = kitOrganization({ view: aKit(), scorecards: { 'sc-hilal': HILAL_CARD } });
  server.use(sessionContinues(), meReturns(user), ...summaries.handlers, ...kits.handlers, ...pipeline.handlers);
  return { ...renderApp(undefined, { route }), summaries };
}

const heading = () => screen.findByRole('heading', { level: 2, name: 'Candidate summary · Application #A-0001 · [Masked profile]' });
const region = (name: string) => screen.getByRole('region', { name });
const articles = () => screen.getAllByRole('article');

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Candidate summary (spec 0019, AC-1, AC-2, AC-4, AC-6)', () => {
  it.each([sena, mert, hilal])('opens for $role from the Application screen’s Candidate summary button at its own address', async (user) => {
    show({ user, route: '/applications/app-1' });

    const open = await screen.findByRole('link', { name: 'Candidate summary' });
    expect(open).toHaveAttribute('href', '/applications/app-1/summary');
    expect(open).toHaveClass('button-secondary');
    await userEvent.click(open);

    expect(await heading()).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to application' })).toHaveAttribute('href', '/applications/app-1');
  });

  it('shows the head, the notice, then the sections in Clarify’s order, and the blocks Must-have first', async () => {
    show();

    const title = await heading();
    const badges = title.nextElementSibling as HTMLElement;
    expect(within(badges).getByText('Masked screening')).toBeInTheDocument();
    expect(within(badges).getByText('Interview')).toHaveClass('stage-badge');
    expect(screen.getByText('POZ-2026-001 — Backend Developer')).toBeInTheDocument();
    const prepared = new Intl.DateTimeFormat('en', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date('2026-12-05T10:00:00Z'));
    expect(screen.getByText(`Put together from recorded evidence on ${prepared}`)).toBeInTheDocument();
    const notice = screen.getByText(/^A summary of recorded evidence, not a recommendation\./);
    await waitFor(() => expect(articles()).toHaveLength(3));

    const sections = screen.getAllByRole('region').map((r) => r.getAttribute('aria-labelledby') && document.getElementById(r.getAttribute('aria-labelledby')!)?.textContent);
    expect(sections).toEqual(['Candidate summary · Application #A-0001 · [Masked profile]', 'At a glance', 'Still open', 'Findings differ', 'Criteria', 'Interviews']);
    expect(notice.compareDocumentPosition(region('At a glance')) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(articles().map((a) => a.getAttribute('aria-labelledby') && document.getElementById(a.getAttribute('aria-labelledby')!)?.textContent)).toEqual([
      '5+ years of backend development in C# Must-have',
      'Kubernetes in production Must-have',
      'React experience Nice-to-have',
    ]);
  });

  it('writes the glance as the card does, counts criteria only, and lists still open and differing criteria in order', async () => {
    show();
    await heading();

    const glance = region('At a glance');
    expect(within(glance).getByText('2/3')).toHaveClass('match-score-figure');
    expect(glance).toHaveTextContent('2/3 criteria met · 1 uncertain · 1 by a person');
    expect(glance).toHaveTextContent('2 interviews recorded · latest on Dec 4, 2026');
    expect(within(glance).getByRole('link', { name: '1 criterion still open' })).toBeInTheDocument();
    expect(within(glance).getByRole('link', { name: '1 criterion with differing findings' })).toBeInTheDocument();
    expect(within(region('Still open')).getAllByRole('listitem').map((li) => li.textContent)).toEqual(['Kubernetes in production Must-have']);
    expect(within(region('Findings differ')).getAllByRole('listitem').map((li) => li.textContent)).toEqual(['5+ years of backend development in C# Must-have']);
    expect(document.body).not.toHaveTextContent(/\d+ ?%|of 2 interviewers|majority|recommend(ed|ation)? to|score:/i);
  });

  it('moves focus to a block’s heading from the lists and to a list’s heading from the glance counts', async () => {
    show();
    await heading();

    await userEvent.click(within(region('Findings differ')).getByRole('link', { name: '5+ years of backend development in C#' }));
    expect(within(articles()[0]).getByRole('heading', { level: 4 })).toHaveFocus();

    await userEvent.click(within(region('At a glance')).getByRole('link', { name: '1 criterion still open' }));
    expect(within(region('Still open')).getByRole('heading', { level: 3 })).toHaveFocus();
    await userEvent.keyboard('{Tab}{Enter}');
    expect(within(articles()[1]).getByRole('heading', { level: 4 })).toHaveFocus();
  });

  it('lists the interviews, each opening the read-only scorecard whose back link returns to the summary', async () => {
    show();
    await heading();

    const interviews = region('Interviews');
    const lines = within(interviews).getAllByRole('link');
    expect(lines.map((l) => l.textContent)).toEqual([
      'Hilal Hiring · interviewed Dec 4, 2026 · 0 met · 1 not met · 1 still unclear · 1 not covered',
      'Sena Specialist · interviewed Dec 3, 2026 · 1 met · 0 not met · 0 still unclear · 2 not covered',
    ]);
    await userEvent.click(lines[0]);

    const back = await screen.findByRole('link', { name: 'Back to the candidate summary' });
    expect(back).toHaveAttribute('href', '/applications/app-1/summary');
    await userEvent.click(back);
    expect(await heading()).toBeInTheDocument();
  });

  it('has no action but its disclosures, and its only links lead to the application, its blocks and read-only scorecards', async () => {
    show();
    await heading();
    await waitFor(() => expect(articles()).toHaveLength(3));

    const main = screen.getByRole('region', { name: 'Candidate summary · Application #A-0001 · [Masked profile]' });
    for (const button of within(main).getAllByRole('button')) expect(button.textContent).toMatch(/^(Show evidence|Interview questions \(\d+\))$/);
    for (const link of within(main).getAllByRole('link')) {
      expect(link.getAttribute('href')).toMatch(/^(\/applications\/app-1|\/applications\/app-1\/scorecards\/sc-[a-z]+|#.+)$/);
    }
    expect(within(main).queryByRole('button', { name: /hire|offer|reject|move|archive|record|assess|scorecard/i })).not.toBeInTheDocument();
  });
});

describe('Candidate summary states (spec 0019, AC-3, AC-6)', () => {
  it('without an assessment says Not assessed yet, each block Not assessed, and keeps the interviews', async () => {
    show({
      summary: aSummary({
        glance: { evidence: 'NotAssessed', earlierEngineVersion: false, assessment: null, interviews: 2, latestInterview: '2026-12-04' },
        blocks: SUMMARY_BLOCKS.map((b) => ({ ...b, evidence: null })),
      }),
    });
    await heading();

    expect(region('At a glance')).toHaveTextContent('Not assessed yet');
    expect(screen.getAllByText('Not assessed')).toHaveLength(3);
    expect(screen.queryByRole('button', { name: /^Show evidence/ })).not.toBeInTheDocument();
    expect(within(region('Interviews')).getAllByRole('link')).toHaveLength(2);
  });

  it.each([
    ['CvReplaced', 'The assessment read a CV that was replaced; its evidence was deleted with it.'],
    ['CvRemoved', 'The assessment read a CV that was removed; its evidence was deleted with it.'],
  ] as const)('after the CV is %s says so and shows no verdict, while findings stay', async (evidence, line) => {
    show({ summary: aSummary({ glance: { evidence, earlierEngineVersion: false, assessment: null, interviews: 2, latestInterview: '2026-12-04' }, blocks: SUMMARY_BLOCKS.map((b) => ({ ...b, evidence: null })) }) });
    await heading();

    expect(region('At a glance')).toHaveTextContent(line);
    expect(screen.getAllByText('No verdict shown — the evidence was deleted')).toHaveLength(3);
    expect(document.querySelector('.verdict-pill')).toBeNull();
    expect(screen.getByText('Could not name a production service they owned.')).toBeInTheDocument();
  });

  it('with no scorecard says No interview recorded yet at a glance, in each block and in Interviews', async () => {
    show({
      summary: aSummary({
        glance: { evidence: 'Assessed', earlierEngineVersion: false, assessment: { met: 1, total: 3, uncertain: 1, byPerson: 1 }, interviews: 0, latestInterview: null },
        blocks: SUMMARY_BLOCKS.map((b) => ({ ...b, findings: [], findingsDiffer: false })),
        findingsDiffer: [],
        interviews: [],
      }),
    });
    await heading();

    expect(screen.getAllByText('No interview recorded yet')).toHaveLength(5);
    expect(within(region('Interviews')).getByText('No interview recorded yet')).toHaveClass('summary-interview-empty');
    expect(screen.queryByRole('region', { name: 'Findings differ' })).not.toBeInTheDocument();
    expect(region('Still open')).toBeInTheDocument();
  });

  it('says Nothing open after the interviews when both lists are empty and an interview is recorded, and nothing without one', async () => {
    const closed = aSummary({ stillOpen: [], findingsDiffer: [], blocks: SUMMARY_BLOCKS.map((b) => ({ ...b, stillOpen: false, findingsDiffer: false })) });
    show({ summary: closed });
    await heading();

    expect(await screen.findByText('Nothing open after the interviews.')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Still open' })).not.toBeInTheDocument();
    expect(within(region('At a glance')).queryByRole('list')).not.toBeInTheDocument();
  });

  it('marks an earlier engine version and a scorecard recorded before the current assessment, and shows both', async () => {
    show({
      summary: aSummary({
        glance: { ...aSummary().glance!, earlierEngineVersion: true },
        interviews: [{ ...SUMMARY_INTERVIEWS[0], beforeAssessment: true }, SUMMARY_INTERVIEWS[1]],
        blocks: [{ ...SUMMARY_BLOCKS[0], findings: [aFinding({ beforeAssessment: true })] }, ...SUMMARY_BLOCKS.slice(1)],
      }),
    });
    await heading();

    expect(region('At a glance')).toHaveTextContent('Made with an earlier engine version');
    expect(within(region('Interviews')).getAllByRole('listitem')[0]).toHaveTextContent('Recorded before the current assessment');
    expect(within(articles()[0]).getByRole('listitem')).toHaveTextContent('Recorded before the current assessment');
  });

  it('shows an archived application of a Closed position with their pills', async () => {
    show({ summary: aSummary({ archived: true, positionStatus: 'Closed' }) });

    const badges = (await heading()).nextElementSibling as HTMLElement;
    expect(within(badges).getByText('Archived')).toBeInTheDocument();
    expect(within(badges).getByText('Closed')).toBeInTheDocument();
    expect(articles()).toHaveLength(3);
  });

  it('after the retention end shows the head and the retention line only', async () => {
    show({ summary: aSummary({ state: 'RetentionEnded', glance: null, stillOpen: [], findingsDiffer: [], blocks: [], interviews: [] }) });
    await heading();

    expect(screen.getByText('Retention period ended — the summary is no longer shown')).toBeInTheDocument();
    expect(screen.getAllByRole('region')).toHaveLength(1);
    expect(screen.queryByRole('article')).not.toBeInTheDocument();
  });

  it('for a position with no criteria shows its line and the Interviews section only', async () => {
    show({ summary: aSummary({ blocks: [], stillOpen: [], findingsDiffer: [] }) });
    await heading();

    expect(screen.getByText('This position has no criteria to summarize.')).toBeInTheDocument();
    expect(screen.getAllByRole('region').map((r) => document.getElementById(r.getAttribute('aria-labelledby')!)?.textContent)).toEqual([
      'Candidate summary · Application #A-0001 · [Masked profile]',
      'Interviews',
    ]);
  });

  it('shows a load error with Try again, which loads again', async () => {
    let calls = 0;
    show({ summary: () => (++calls === 1 ? problem(500, 'server-error') : Response.json(aSummary())) });

    expect(await screen.findByText('The candidate summary could not be loaded.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await heading()).toBeInTheDocument();
    expect(calls).toBe(2);
  });

  it.each([
    [404, 'not-found', 'This application was not found.'],
    [403, 'auth.forbidden', 'You do not have permission to see this candidate summary.'],
  ])('answers %i with its own card', async (status, code, text) => {
    show({ summary: problem(status, code) });

    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(screen.queryByRole('article')).not.toBeInTheDocument();
  });

  it('shows every text in Turkish, with no raw key or missing key in either language', async () => {
    const { i18n, container, missingKeys } = show();
    await heading();
    expect(rawKeysIn(container)).toEqual([]);

    await i18n.changeLanguage('tr');

    expect(await screen.findByRole('heading', { level: 2, name: 'Aday özeti · Başvuru #A-0001 · [Maskeli profil]' })).toBeInTheDocument();
    expect(screen.getByText(/^Kayıtlı kanıtların özeti; bir öneri değildir\./)).toBeInTheDocument();
    expect(region('Kısaca')).toHaveTextContent('2/3 kriter karşılanıyor · 1 belirsiz');
    expect(within(region('Kısaca')).getByRole('link', { name: '1 kriter hâlâ açık' })).toBeInTheDocument();
    expect(region('Bulgular farklı')).toBeInTheDocument();
    expect(region('Kriterler')).toBeInTheDocument();
    expect(region('Mülakatlar')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Başvuruya dön' })).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });
});
