import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import {
  aKit,
  aKitQuestion,
  aKitSuggestion,
  anApplication,
  assessedView,
  asHiringManager,
  emptyKit,
  hilal,
  kitOrganization,
  matchOrganization,
  meReturns,
  mert,
  pipelineOrganization,
  problem,
  sena,
  sessionContinues,
} from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { InterviewKitView } from './kitApi';
import { APPLICATIONS_URL } from './pipelineApi';

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

type Scripted = InterviewKitView | Response | (() => Promise<Response>);

function show(person: CurrentUser = sena, { kit = aKit(), script = [] as Scripted[], before = [] as Parameters<typeof server.use> } = {}) {
  const organization = kitOrganization({ view: kit, script });
  const match = matchOrganization({ view: assessedView() });
  const pipeline = pipelineOrganization({ applications: [anApplication()] });
  server.use(sessionContinues(), meReturns(person), ...before, ...organization.handlers, ...match.handlers, ...pipeline.handlers);
  const rendered = renderApp(undefined, { route: '/applications/app-1' });
  return { ...rendered, kit: organization, user: userEvent.setup() };
}

const card = () => screen.findByRole('region', { name: /^Interview kit/ });
const suggestButton = () => screen.findByRole('button', { name: /^(Suggest interview questions|Writing questions)/ });
const group = (name: string) => screen.getByRole('list', { name });
const status = () => document.querySelector<HTMLElement>('.kit-card')!.previousElementSibling as HTMLElement;
const day = (iso: string, language = 'en') => new Intl.DateTimeFormat(language, { dateStyle: 'medium' }).format(new Date(iso));

const QUESTION = aKitQuestion();
const SUGGESTION = aKitSuggestion();

describe('Interview kit card (spec 0018, AC-10)', () => {
  it('sits in the left column below Criteria match and above History, the suggest button below Assessment information', async () => {
    show();

    const region = await card();
    const main = region.parentElement!;
    expect(main).toHaveClass('application-main');
    await waitFor(() => expect(Array.from(main.querySelectorAll(':scope > section h3'), (h) => h.textContent)).toEqual(['Criteria match', 'Interview kit · 0 questions', 'History']));
    const button = await suggestButton();
    expect(button.closest('.application-side')).not.toBeNull();
    expect(button.closest('.kit-suggest')!.previousElementSibling).toHaveAccessibleName('Assessment information');
  });

  it('says so when the kit is empty, with the notice strip and an empty Scorecards section', async () => {
    show();

    const region = await card();
    expect(await within(region).findByText('No interview questions yet.')).toBeInTheDocument();
    expect(region.querySelector('.kit-notice')).toHaveTextContent(
      'The engine only suggests. A question is used only after a person accepts it. Findings are recorded by people; nothing here moves or archives the application.',
    );
    const scorecards = within(region).getByRole('region', { name: 'Scorecards' });
    expect(within(scorecards).getByText('No scorecards yet.')).toBeInTheDocument();
    expect(within(scorecards).getByRole('link', { name: 'Record scorecard' })).toHaveAttribute('href', '/applications/app-1/scorecard');
  });

  it('shows the loading state', async () => {
    show(sena, { before: [http.get(`${APPLICATIONS_URL}/app-1/interview-kit`, () => new Promise<Response>(() => {}))] });

    const region = await card();
    expect(within(region).getByText('Loading the interview kit…')).toBeInTheDocument();
  });

  it('draws one group per criterion with questions: bold criterion, type badge, verdict pill, numbered questions with listen-for and origin', async () => {
    const human = aKitQuestion({ id: 'q-2', question: 'What did you change after the last incident?', listenFor: null, origin: 'Human', addedBy: 'Mert Manager' });
    show(sena, { kit: aKit({ questions: [QUESTION, human] }) });

    const region = await card();
    await within(region).findByRole('heading', { name: 'Interview kit · 2 questions' });
    const list = group('Kubernetes in production');
    const groupBox = list.closest('.kit-group')!;
    expect(groupBox.querySelector('.kit-group-heading')).toHaveTextContent('Kubernetes in production');
    expect(groupBox.querySelector('.criterion-type-badge')).toHaveTextContent('Must-have');
    expect(groupBox.querySelector('.verdict-pill')).toHaveTextContent('Uncertain');
    const items = within(list).getAllByRole('listitem');
    expect(items[0]).toHaveTextContent('1. Which clusters did you run in production, and how large were they?');
    expect(items[0]).toHaveTextContent('Listen for: Names the cluster size, the upgrades and an incident.');
    expect(items[0]).toHaveTextContent('From engine suggestion');
    expect(items[1]).toHaveTextContent('2. What did you change after the last incident?');
    expect(items[1]).not.toHaveTextContent('Listen for');
    expect(items[1]).toHaveTextContent('Added by Mert Manager');
    expect(within(items[0]).getByRole('button', { name: 'Remove question 1 for ‘Kubernetes in production’' })).toBeInTheDocument();
    // Only criteria with questions or suggestions have a group.
    expect(region.querySelectorAll('.kit-group')).toHaveLength(1);
  });

  it('keeps the engine’s words as text, never markup', async () => {
    show(sena, { kit: aKit({ suggestions: [aKitSuggestion({ question: '<b>Which</b> clusters did you run?' })] }) });

    const region = await card();
    expect(await within(region).findByText('<b>Which</b> clusters did you run?')).toBeInTheDocument();
    expect(region.querySelector('b')).toBeNull();
  });

  it('shows HR the undecided suggestions with the ENGINE SUGGESTION pill, the run line and the actions, named by question', async () => {
    show(sena, { kit: aKit({ questions: [QUESTION], suggestions: [SUGGESTION] }) });

    const region = await card();
    await within(region).findByText('How did you roll out a change to a production cluster?');
    const items = within(group('Kubernetes in production')).getAllByRole('listitem');
    expect(items[1].querySelector('.engine-suggestion-pill')).toHaveTextContent('Engine suggestion');
    expect(items[1]).toHaveTextContent('Listen for: Describes the rollout steps and how they checked it.');
    const actions = within(items[1]).getByRole('group', { name: 'Suggestion 2 for ‘Kubernetes in production’' });
    expect(within(actions).getByRole('button', { name: 'Accept question 2 for ‘Kubernetes in production’' })).toHaveClass('button-primary');
    expect(within(actions).getByRole('button', { name: 'Edit and accept question 2 for ‘Kubernetes in production’' })).toHaveClass('button-secondary');
    expect(within(actions).getByRole('button', { name: 'Dismiss question 2 for ‘Kubernetes in production’' })).toHaveClass('button-secondary');
    expect(region.querySelector('.kit-run')).toHaveTextContent(`Suggested by Claude Opus 5.5 · ${day('2026-12-05T09:35:00Z')}`);
  });

  it.each([
    [{ setAsideByRules: 2, setAsideProtected: 1 }, ['2 suggestions were set aside by the rules.', '1 question was set aside because it may touch a protected characteristic.']],
    [{ fromEarlierAssessment: true }, ['Suggested from an earlier assessment.']],
    [{ kept: 0, undecided: 0 }, ['The engine suggested no usable question.']],
    [{ kept: 2, undecided: 0 }, ['All suggestions reviewed.']],
  ])('shows the run’s lines: %o', async (change, lines) => {
    const base = aKit({ suggestions: [SUGGESTION] });
    show(sena, { kit: { ...base, run: { ...base.run!, ...change } } });

    const region = await card();
    await waitFor(() => expect(region.querySelector('.kit-run')).not.toBeNull());
    for (const line of lines) expect(region.querySelector('.kit-run')).toHaveTextContent(line);
  });

  it.each([
    ['en', 1, '1 question was set aside because it may touch a protected characteristic.'],
    ['en', 2, '2 questions were set aside because they may touch a protected characteristic.'],
    ['tr', 1, '1 soru korunan bir özelliğe değinebileceği için ayrıldı.'],
    ['tr', 2, '2 soru korunan bir özelliğe değinebileceği için ayrıldı.'],
  ] as const)('says the protected set-aside line as the spec does (%s, %i; VERIFY r1 F-4)', async (language, count, line) => {
    const base = aKit({ suggestions: [SUGGESTION] });
    const { i18n } = show(sena, { kit: { ...base, run: { ...base.run!, setAsideProtected: count } } });
    const region = await card();
    await i18n.changeLanguage(language);

    await waitFor(() => expect(Array.from(region.querySelectorAll('.kit-run .kit-meta'), (p) => p.textContent)).toContain(line));
  });

  it('shows the Hiring Manager the kit read-only: no suggest button, no suggestion, no Add, Accept or Remove; Record scorecard stays', async () => {
    show(hilal, { kit: asHiringManager(aKit({ questions: [QUESTION], suggestions: [SUGGESTION] })) });

    const region = await card();
    await within(region).findByText('Which clusters did you run in production, and how large were they?');
    expect(within(region).queryByText('How did you roll out a change to a production cluster?')).toBeNull();
    expect(within(region).queryByRole('button', { name: /Remove|Accept|Dismiss|Add question/ })).toBeNull();
    expect(screen.queryByRole('button', { name: /Suggest interview questions/ })).toBeNull();
    expect(within(region).getByRole('link', { name: 'Record scorecard' })).toBeInTheDocument();
    // The first group follows the header directly, so the header's divider is the only one (VERIFY r1 Info-5; kitStyles.test.ts).
    expect(region.querySelector('.kit-card-header')!.nextElementSibling).toHaveClass('kit-group');
  });

  it('lists the submitted scorecards, each opening read-only, and offers Replace my scorecard when one is one’s own', async () => {
    const kit = aKit({
      overrides: {
        scorecards: [
          { id: 'sc-1', author: 'Hilal Hiring', mine: false, interviewDate: '2026-12-03', submittedAt: '2026-12-03T15:00:00Z', met: 3, notMet: 1, stillUnclear: 2, notCovered: 3 },
          { id: 'sc-2', author: 'Sena Specialist', mine: true, interviewDate: '2026-12-04', submittedAt: '2026-12-04T15:00:00Z', met: 1, notMet: 0, stillUnclear: 1, notCovered: 1 },
        ],
        myScorecardId: 'sc-2',
      },
    });
    show(sena, { kit });

    const scorecards = await screen.findByRole('region', { name: 'Scorecards' });
    const first = await within(scorecards).findByRole('link', { name: /^Hilal Hiring/ });
    expect(first).toHaveTextContent(`Hilal Hiring · interviewed ${new Intl.DateTimeFormat('en', { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date('2026-12-03T00:00:00Z'))} · 3 met · 1 not met · 2 still unclear · 3 not covered`);
    expect(first).toHaveAttribute('href', '/applications/app-1/scorecards/sc-1');
    expect(within(scorecards).getByRole('link', { name: 'Replace my scorecard' })).toHaveAttribute('href', '/applications/app-1/scorecard');
  });

  it('shows nothing but the fact once the retention period has ended', async () => {
    show(sena, { kit: { ...aKit({ questions: [QUESTION] }), retentionEnded: true, suggest: { unavailable: 'RetentionEnded', uncertain: 0 } } });

    const region = await card();
    expect(await within(region).findByText('Retention period ended — the interview kit and scorecards are no longer shown')).toBeInTheDocument();
    expect(within(region).getByRole('heading', { name: 'Interview kit' })).toBeInTheDocument();
    expect(within(region).queryByText(QUESTION.question)).toBeNull();
    expect(within(region).queryByRole('region', { name: 'Scorecards' })).toBeNull();
    expect(screen.queryByRole('button', { name: /Suggest interview questions/ })).toBeNull();
  });

  it('shows a load error with Try again, which loads the kit again', async () => {
    let calls = 0;
    const { user } = show(sena, {
      before: [
        http.get(`${APPLICATIONS_URL}/app-1/interview-kit`, () => (++calls === 1 ? problem(500, 'server') : HttpResponse.json(aKit({ questions: [QUESTION] })))),
      ],
    });

    const region = await card();
    expect(await within(region).findByText('The interview kit could not be loaded.')).toBeInTheDocument();
    await user.click(within(region).getByRole('button', { name: 'Try again' }));
    expect(await within(region).findByText(QUESTION.question)).toBeInTheDocument();
  });

  it('links an Uncertain match row with kit questions to its group, moving focus there', async () => {
    const { user } = show(sena, { kit: aKit({ questions: [QUESTION, aKitQuestion({ id: 'q-2', question: 'How did you upgrade the clusters safely?' })] }) });

    const link = await screen.findByRole('link', { name: '→ 2 interview questions' });
    expect(link.closest('.match-row')).toHaveAccessibleName('Kubernetes in production');
    expect(link).toHaveAttribute('href', '#kit-criterion-c-2');
    expect(document.querySelectorAll('.match-kit-link')).toHaveLength(1);
    await user.click(link);
    expect(document.activeElement).toHaveTextContent('Kubernetes in production');
    expect(document.activeElement).toHaveClass('kit-group-heading');
  });

  it('shows everything in Turkish', async () => {
    const kit = aKit({
      questions: [aKitQuestion({ origin: 'Human', addedBy: 'Mert Manager' })],
      suggestions: [SUGGESTION],
      overrides: { scorecards: [{ id: 'sc-1', author: 'Hilal Hiring', mine: false, interviewDate: '2026-12-03', submittedAt: '2026-12-03T15:00:00Z', met: 1, notMet: 0, stillUnclear: 1, notCovered: 1 }] },
    });
    const { i18n, container } = show(mert, { kit: { ...kit, run: { ...kit.run!, setAsideProtected: 1 } } });
    await i18n.changeLanguage('tr');

    const region = await screen.findByRole('region', { name: 'Mülakat kiti · 1 soru' });
    await within(region).findByText(SUGGESTION.question);
    expect(within(region).getByRole('button', { name: '‘Kubernetes in production’ için 2. soruyu kabul et' })).toBeInTheDocument();
    expect(within(region).getByRole('button', { name: '‘Kubernetes in production’ için 1. soruyu kaldır' })).toBeInTheDocument();
    expect(region).toHaveTextContent('Dinlenecek: Names the cluster size, the upgrades and an incident.');
    expect(region).toHaveTextContent('Ekleyen: Mert Manager');
    expect(region).toHaveTextContent('1 soru korunan bir özelliğe değinebileceği için ayrıldı.');
    expect(region.querySelector('.kit-notice')).toHaveTextContent('Motor yalnızca önerir.');
    expect(within(region).getByRole('region', { name: 'Değerlendirme formları' })).toHaveTextContent('1 karşılıyor · 0 karşılamıyor · 1 hâlâ belirsiz · 1 konuşulmadı');
    expect(screen.getByRole('button', { name: 'Mülakat sorusu öner (1 belirsiz)' })).toHaveAccessibleDescription(
      'Belirsiz kriterleri ve kanıtlarını kuruluşunuzun motor sağlayıcısına gönderir. Bu ücretli bir çağrıdır.',
    );
    expect(screen.getByRole('link', { name: '→ 1 mülakat sorusu' })).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
  });
});

describe('Accept, dismiss and remove (spec 0018, AC-6, AC-10)', () => {
  it('accepts a suggestion as it is, announces it, and moves focus to the next row’s first action', async () => {
    const second = aKitSuggestion({ id: 's-2', question: 'Which tools did you use to watch the cluster?' });
    const { user, kit } = show(sena, { kit: aKit({ suggestions: [SUGGESTION, second] }) });

    await screen.findByText(SUGGESTION.question);
    await user.click(screen.getByRole('button', { name: 'Accept question 1 for ‘Kubernetes in production’' }));

    await screen.findByRole('heading', { name: 'Interview kit · 1 question' });
    expect(kit.requests.at(-1)).toMatchObject({ method: 'POST', url: '/api/v1/interview-question-suggestions/s-1/accept', body: {} });
    const items = within(group('Kubernetes in production')).getAllByRole('listitem');
    expect(items[0]).toHaveTextContent('1. How did you roll out a change to a production cluster?');
    expect(items[0]).toHaveTextContent('From engine suggestion');
    await waitFor(() => expect(document.activeElement).toHaveAccessibleName('Remove question 1 for ‘Kubernetes in production’'));
    expect(status()).toHaveTextContent('Question added to the kit: How did you roll out a change to a production cluster?');
  });

  it('dismisses the last suggestion of a group, focus going to the group heading', async () => {
    const { user } = show(sena, { kit: aKit({ suggestions: [SUGGESTION] }) });

    await screen.findByText(SUGGESTION.question);
    await user.click(screen.getByRole('button', { name: 'Dismiss question 1 for ‘Kubernetes in production’' }));

    await waitFor(() => expect(screen.queryByText(SUGGESTION.question)).toBeNull());
    // The group is gone with its last row: focus goes to the card's heading.
    await waitFor(() => expect(document.activeElement).toHaveTextContent('Interview kit · 0 questions'));
    expect(status()).toHaveTextContent('Suggestion dismissed: How did you roll out a change to a production cluster?');
  });

  it('removes a question, focus going to the next row, else the group heading', async () => {
    const second = aKitQuestion({ id: 'q-2', question: 'How did you upgrade the clusters safely?' });
    const { user, kit } = show(sena, { kit: aKit({ questions: [QUESTION, second], suggestions: [SUGGESTION] }) });

    await screen.findByText(QUESTION.question);
    await user.click(screen.getByRole('button', { name: 'Remove question 1 for ‘Kubernetes in production’' }));

    await waitFor(() => expect(screen.queryByText(QUESTION.question)).toBeNull());
    expect(kit.requests.at(-1)).toMatchObject({ method: 'POST', url: '/api/v1/interview-kit/questions/q-1/removal' });
    await waitFor(() => expect(document.activeElement).toHaveAccessibleName('Remove question 1 for ‘Kubernetes in production’'));
    expect(status()).toHaveTextContent('Question removed: Which clusters did you run in production, and how large were they?');
  });

  it('marks the row busy, keeps the button focusable and ignores a second press while a decision is sent', async () => {
    let calls = 0;
    let release = () => {};
    const answered = new Promise<void>((resolve) => (release = resolve));
    const { user } = show(sena, {
      kit: aKit({ suggestions: [SUGGESTION] }),
      before: [
        http.post('/api/v1/interview-question-suggestions/:sid/accept', async () => {
          calls++;
          await answered;
          return problem(500, 'server');
        }),
      ],
    });

    await screen.findByText(SUGGESTION.question);
    const accept = screen.getByRole('button', { name: 'Accept question 1 for ‘Kubernetes in production’' });
    await user.click(accept);
    expect(accept).toHaveAttribute('aria-busy', 'true');
    expect(accept).toHaveAttribute('aria-disabled', 'true');
    expect(accept.closest('li')).toHaveAttribute('aria-busy', 'true');
    await user.click(accept);
    release();

    expect(await screen.findByText('The change could not be saved. Try again.')).toBeInTheDocument();
    expect(calls).toBe(1);
    expect(within(await card()).queryByRole('button', { name: 'Reload' })).toBeNull();
  });

  it.each([
    ['kit.changed', 'The kit changed meanwhile. Nothing was changed. Reload to see the current kit.'],
    ['kit.decided', 'This suggestion was already decided. Reload to see the current kit.'],
    ['kit.replaced', 'This suggestion was replaced by newer suggestions. Reload to see them.'],
    ['kit.full', 'The kit already holds 40 questions. Remove one before adding another.'],
    ['kit.archived', 'The application is archived. Nothing was changed.'],
    ['kit.retention-ended', 'The retention period has ended. Nothing was changed.'],
  ])('shows the refusal %s with Reload, focus on the message', async (code, text) => {
    const { user, kit } = show(sena, {
      kit: aKit({ suggestions: [SUGGESTION] }),
      before: [http.post('/api/v1/interview-question-suggestions/:sid/dismiss', () => problem(409, code))],
    });

    await screen.findByText(SUGGESTION.question);
    await user.click(screen.getByRole('button', { name: 'Dismiss question 1 for ‘Kubernetes in production’' }));

    const alert = await within(await card()).findByRole('alert');
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(document.activeElement).toBe(alert));
    const reads = kit.requests.filter((r) => r.method === 'GET').length;
    await user.click(within(await card()).getByRole('button', { name: 'Reload' }));
    await waitFor(() => expect(kit.requests.filter((r) => r.method === 'GET').length).toBe(reads + 1));
    await waitFor(() => expect(document.activeElement).toHaveTextContent(/^Interview kit/));
  });

  it('offers no change once the application is archived', async () => {
    show(sena, { kit: { ...aKit({ questions: [QUESTION] }), archived: true, suggest: { unavailable: 'Archived', uncertain: 1 } } });

    const region = await card();
    await within(region).findByText(QUESTION.question);
    expect(within(region).queryByRole('button', { name: /Remove|Add question/ })).toBeNull();
    expect(within(region).queryByRole('link', { name: 'Record scorecard' })).toBeNull();
  });

  it('reads the kit again after a new assessment', async () => {
    const { user, kit } = show(sena, { kit: emptyKit() });

    const again = await screen.findByRole('button', { name: 'Assess again' });
    const reads = () => kit.requests.filter((r) => r.method === 'GET').length;
    await waitFor(() => expect(reads()).toBe(1));
    await user.click(again);
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Assess again' }));
    await waitFor(() => expect(reads()).toBe(2));
  });
});
