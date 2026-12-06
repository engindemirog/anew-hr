import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import {
  aKit,
  aKitQuestion,
  aKitSuggestion,
  anApplication,
  assessedView,
  asHiringManager,
  engineUnavailable,
  hilal,
  kitOrganization,
  matchOrganization,
  meReturns,
  pipelineOrganization,
  problem,
  sena,
  sessionContinues,
} from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { InterviewKitView } from './kitApi';
import { APPLICATIONS_URL } from './pipelineApi';

const RUNS_URL = `${APPLICATIONS_URL}/app-1/interview-question-runs`;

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
const status = () => document.querySelector<HTMLElement>('.kit-card')!.previousElementSibling as HTMLElement;

const QUESTION = aKitQuestion();
const SUGGESTION = aKitSuggestion();

describe('Suggest interview questions (spec 0018, AC-4, AC-5, AC-10)', () => {
  it('is not shown to the Hiring Manager', async () => {
    show(hilal, { kit: asHiringManager(aKit()) });

    await card();
    await waitFor(() => expect(document.querySelector('.kit-group, .kit-line')).not.toBeNull());
    expect(screen.queryByRole('button', { name: /Suggest interview questions/ })).toBeNull();
  });

  it('offers HR the violet button with its uncertain count and the paid-call line', async () => {
    show();

    const button = await suggestButton();
    expect(button).toHaveAccessibleName('Suggest interview questions (1 uncertain)');
    expect(button).toHaveClass('button-primary');
    expect(button).not.toHaveAttribute('aria-disabled');
    expect(button).toHaveAccessibleDescription('Sends the uncertain criteria and their evidence to your organization’s engine provider. This is a paid call.');
  });

  it.each([
    ['NoAssessment', 'No match assessment yet'],
    ['EvidenceDeleted', 'The assessment’s evidence was deleted'],
    ['NoUncertain', 'No uncertain criteria'],
    ['PositionNotOpen', 'The position is not open'],
    ['Archived', 'The application is archived'],
    ['RetentionEnded', 'Retention period ended'],
  ] as const)('is unavailable with its reason when %s, keeping focus and sending nothing', async (reason, text) => {
    const { user, kit } = show(sena, { kit: { ...aKit(), suggest: { unavailable: reason, uncertain: 0 } } });

    const button = await suggestButton();
    expect(button).toHaveAccessibleName('Suggest interview questions');
    expect(button).toHaveAttribute('aria-disabled', 'true');
    expect(button).toHaveAccessibleDescription(text);
    button.focus();
    await user.keyboard('{Enter}');
    expect(document.activeElement).toBe(button);
    expect(kit.requests.filter((r) => r.method === 'POST')).toEqual([]);
  });

  it.each([
    ['en', 'Writing questions… this can take a minute', 'Questions for this application are already being written'],
    ['tr', 'Sorular yazılıyor… bu bir dakika sürebilir', 'Bu başvurunun soruları zaten yazılıyor'],
  ] as const)('shows a request running in another session as running and unavailable before it is pressed (%s, VERIFY r1 F-2)', async (language, label, reason) => {
    const { user, kit, i18n } = show(sena, { kit: { ...aKit(), suggest: { unavailable: 'Running', uncertain: 2 } } });
    await i18n.changeLanguage(language);

    const button = await screen.findByRole('button', { name: label });
    expect(button).toHaveAttribute('aria-busy', 'true');
    expect(button).toHaveAttribute('aria-disabled', 'true');
    expect(button).toHaveAccessibleDescription(reason);
    button.focus();
    await user.keyboard('{Enter}');
    expect(document.activeElement).toBe(button);
    expect(kit.requests.filter((r) => r.method === 'POST')).toEqual([]);
  });

  it('runs with the button saying so, busy and keeping focus, then shows and announces the suggestions', async () => {
    let release = () => {};
    const answered = new Promise<void>((resolve) => (release = resolve));
    const fresh = aKit({ suggestions: [SUGGESTION] });
    const { user, kit } = show(sena, {
      script: [
        async () => {
          await answered;
          return HttpResponse.json({ ...fresh, run: { ...fresh.run!, setAsideByRules: 1 } });
        },
      ],
    });

    const button = await suggestButton();
    await user.click(button);
    expect(button).toHaveTextContent('Writing questions… this can take a minute');
    expect(button).toHaveAttribute('aria-busy', 'true');
    expect(button).toHaveAttribute('aria-disabled', 'true');
    expect(document.activeElement).toBe(button);
    expect(status()).toHaveTextContent('Writing questions… this can take a minute');
    await user.click(button);
    release();

    expect(await screen.findByText(SUGGESTION.question)).toBeInTheDocument();
    await waitFor(() => expect(status()).toHaveTextContent('1 question suggested. 1 suggestion was set aside by the rules.'));
    expect(kit.requests.filter((r) => r.url === RUNS_URL)).toHaveLength(1);
  });

  it('announces when the engine suggested no usable question', async () => {
    const empty = aKit();
    const { user } = show(sena, {
      script: [{ ...empty, run: { id: 'run-2', model: 'claude-opus-5-5', suggestedAt: '2026-12-05T10:00:00Z', suggestedBy: 'Sena Specialist', kept: 0, setAsideByRules: 0, setAsideProtected: 2, undecided: 0, fromEarlierAssessment: false } }],
    });

    await user.click(await suggestButton());
    await waitFor(() => expect(status()).toHaveTextContent('The engine suggested no usable question. 2 suggestions were set aside because they touched a protected characteristic.'));
  });

  it('asks the replace confirmation first while suggestions are undecided; cancelling sends nothing', async () => {
    const { user, kit } = show(sena, { kit: aKit({ suggestions: [SUGGESTION, aKitSuggestion({ id: 's-2', question: 'Which tools did you use to watch the cluster?' })] }) });

    const button = await suggestButton();
    await user.click(button);
    const dialog = await screen.findByRole('dialog', { name: 'Replace the suggestions?' });
    expect(dialog).toHaveTextContent('2 suggestions are not decided yet. New suggestions replace them; the kit’s questions stay. This is a paid call.');
    await user.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(document.activeElement).toBe(button);
    expect(kit.requests.filter((r) => r.url === RUNS_URL)).toEqual([]);

    await user.click(button);
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Suggest again' }));
    await waitFor(() => expect(kit.requests.filter((r) => r.url === RUNS_URL)).toHaveLength(1));
    expect(await screen.findByText(/round/)).toBeInTheDocument();
  });

  it.each([
    ['NotConfigured', 'The engine is not set up. An Administrator sets up the engine provider. The earlier suggestions stay.'],
    ['KeyRejected', 'The engine provider refused the request. Ask an Administrator to check the engine provider. The earlier suggestions stay.'],
    ['ModelNotAvailable', 'The engine provider refused the request. Ask an Administrator to check the engine provider. The earlier suggestions stay.'],
    ['Unreachable', 'The engine provider could not be reached. Nothing was suggested. Try again later.'],
    ['RateLimited', 'The engine provider is busy right now. Nothing was suggested. Try again later.'],
    ['TimeLimit', 'The engine took too long to answer. Nothing was suggested. Try again later.'],
    ['InvalidAnswer', 'The engine’s answer could not be used; nothing was suggested. Try again.'],
  ])('shows and announces the engine being unavailable (%s) on the card, the earlier kit kept', async (reason, text) => {
    const { user } = show(sena, { kit: aKit({ questions: [QUESTION] }), script: [engineUnavailable(reason)] });

    await user.click(await suggestButton());
    const region = await card();
    expect(await within(region).findByRole('alert')).toHaveTextContent(text);
    expect(within(region).getByText(QUESTION.question)).toBeInTheDocument();
  });

  it('shows a server error', async () => {
    const { user } = show(sena, { script: [problem(500, 'server')] });

    await user.click(await suggestButton());
    expect(await within(await card()).findByRole('alert')).toHaveTextContent('The questions could not be suggested. Nothing was stored. Try again.');
  });

  it.each([
    ['kit.running', 'Questions for this application are already being written. Wait for them to finish.', false],
    ['kit.no-uncertain', 'No criterion is uncertain, so no questions were suggested.', true],
    ['kit.changed', 'The assessment, the CV or the application changed while the engine worked. Nothing was stored. Reload, then ask again.', true],
  ])('shows the refusal %s, with Reload where the view is outdated', async (code, text, reload) => {
    const { user, kit } = show(sena, { script: [problem(409, code)] });

    await user.click(await suggestButton());
    const region = await card();
    expect(await within(region).findByRole('alert')).toHaveTextContent(text);
    const button = within(region).queryByRole('button', { name: 'Reload' });
    expect(button !== null).toBe(reload);
    if (button) {
      const reads = kit.requests.filter((r) => r.method === 'GET').length;
      await user.click(button);
      await waitFor(() => expect(kit.requests.filter((r) => r.method === 'GET').length).toBe(reads + 1));
    }
  });
});
