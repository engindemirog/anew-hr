import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import {
  ada,
  aKit,
  aKitQuestion,
  anApplication,
  assessedView,
  hilal,
  kitOrganization,
  matchOrganization,
  meReturns,
  pipelineOrganization,
  problem,
  sena,
  sessionContinues,
} from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { InterviewKitView, ScorecardView } from './kitApi';
import { APPLICATIONS_URL } from './pipelineApi';

const SUBMIT_URL = `${APPLICATIONS_URL}/app-1/scorecards`;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

const QUESTION = aKitQuestion();

const SUBMITTED: ScorecardView = {
  id: 'sc-1',
  applicationId: 'app-1',
  candidateBusinessId: 'A-0001',
  author: 'Hilal Hiring',
  mine: false,
  interviewDate: '2026-12-03',
  submittedAt: '2026-12-03T15:00:00Z',
  blocks: [
    { criterionId: 'c-1', place: 1, criterionText: '5+ years of backend development in C#', criterionType: 'Required', finding: 'Met', note: 'Talked through six years of services in C#.' },
    { criterionId: 'c-2', place: 2, criterionText: 'Kubernetes in production', criterionType: 'Required', finding: 'StillUnclear', note: null },
    { criterionId: 'c-3', place: 3, criterionText: 'React experience', criterionType: 'Preferred', finding: 'NotCovered', note: null },
  ],
};

function show(
  person: CurrentUser = sena,
  { kit = aKit({ questions: [QUESTION] }) as InterviewKitView, route = '/applications/app-1/scorecard', before = [] as Parameters<typeof server.use> } = {},
) {
  const organization = kitOrganization({ view: kit, scorecards: { 'sc-1': SUBMITTED } });
  const match = matchOrganization({ view: assessedView() });
  const pipeline = pipelineOrganization({ applications: [anApplication()] });
  server.use(sessionContinues(), meReturns(person), ...before, ...organization.handlers, ...match.handlers, ...pipeline.handlers);
  const rendered = renderApp(undefined, { route });
  return { ...rendered, kit: organization, user: userEvent.setup() };
}

const block = (name: string) => screen.getByRole('group', { name });
const day = (date: string, language = 'en') => new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(`${date}T00:00:00Z`));

async function fill(user: ReturnType<typeof userEvent.setup>) {
  await user.click(within(block('5+ years of backend development in C#')).getByRole('radio', { name: 'Met' }));
  await user.type(within(block('5+ years of backend development in C#')).getByRole('textbox', { name: 'Note' }), 'Talked through six years of services in C#.');
  await user.click(within(block('Kubernetes in production')).getByRole('radio', { name: 'Still unclear' }));
  await user.click(within(block('React experience')).getByRole('radio', { name: 'Not covered' }));
}

describe('Interview scorecard screen (spec 0018, AC-7, AC-10)', () => {
  it('shows the masked heading, the reminder, the interview date and one fieldset per criterion with its context', async () => {
    const { container } = show();

    expect(await screen.findByRole('heading', { level: 2, name: 'Interview scorecard · Application #A-0001 · [Masked profile]' })).toBeInTheDocument();
    expect(document.querySelector('.masked-badge')).toHaveTextContent('Masked screening');
    expect(screen.getByRole('link', { name: 'Back to the application' })).toHaveAttribute('href', '/applications/app-1');
    expect(document.querySelector('.scorecard-reminder')).toHaveTextContent(
      /^Write what the interview showed about the criterion, not about the person's identity, health or private life\.$/,
    );
    const date = screen.getByLabelText('Interview date');
    expect(date).toHaveValue('2026-12-05');
    expect(date).toHaveAttribute('max', '2026-12-05');
    expect(date).toHaveAttribute('min', '2026-09-06');
    expect(date).toHaveAccessibleDescription('Today or up to 90 days back.');

    const groups = Array.from(document.querySelectorAll('.scorecard-fieldset > legend'), (l) => l.textContent);
    expect(groups).toEqual(['5+ years of backend development in C#', 'Kubernetes in production', 'React experience']);
    const kubernetes = block('Kubernetes in production');
    expect(kubernetes.querySelector('.criterion-type-badge')).toHaveTextContent('Must-have');
    expect(kubernetes.querySelector('.verdict-pill')).toHaveTextContent('Uncertain');
    expect(within(kubernetes).getByRole('list', { name: 'Interview questions for Kubernetes in production' })).toHaveTextContent(
      `${QUESTION.question}Listen for: ${QUESTION.listenFor}`,
    );
    const finding = within(kubernetes).getByRole('radiogroup', { name: 'Finding' });
    expect(within(finding).getAllByRole('radio').map((r) => r.closest('label')!.textContent)).toEqual(['Met', 'Not met', 'Still unclear', 'Not covered']);
    expect(within(kubernetes).getByRole('textbox', { name: 'Note' })).toHaveAccessibleDescription(
      'Required for Met and Not met: 10 to 1000 characters. Otherwise optional, at most 1000. 0 / 1000 characters',
    );
    expect(screen.getByRole('button', { name: 'Submit scorecard' })).toHaveClass('button-primary');
    expect(screen.getByRole('link', { name: 'Cancel' })).toHaveAttribute('href', '/applications/app-1');
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('takes today and the 90-day bound from the UTC calendar, as the server does, even late in the evening east of UTC', async () => {
    // 22:30 UTC on 5 December is already 6 December in Istanbul (UTC+3): the local getters would offer tomorrow. The
    // browser's zone is simulated on the local calendar getters, so the test holds on any machine's zone (a runtime
    // process.env.TZ change is not honoured everywhere).
    const east = (date: Date) => new Date(date.getTime() + 3 * 60 * 60 * 1000);
    const spies = [
      vi.spyOn(Date.prototype, 'getFullYear').mockImplementation(function (this: Date) {
        return east(this).getUTCFullYear();
      }),
      vi.spyOn(Date.prototype, 'getMonth').mockImplementation(function (this: Date) {
        return east(this).getUTCMonth();
      }),
      vi.spyOn(Date.prototype, 'getDate').mockImplementation(function (this: Date) {
        return east(this).getUTCDate();
      }),
    ];
    vi.setSystemTime(new Date('2026-12-05T22:30:00Z'));
    try {
      expect(new Date().getDate()).toBe(6);
      show();

      const date = await screen.findByLabelText('Interview date');
      expect(date).toHaveValue('2026-12-05');
      expect(date).toHaveAttribute('max', '2026-12-05');
      expect(date).toHaveAttribute('min', '2026-09-06');
    } finally {
      spies.forEach((spy) => spy.mockRestore());
    }
  });

  it('shows the loading state', async () => {
    show(sena, { before: [http.get(`${APPLICATIONS_URL}/app-1/interview-kit`, () => new Promise<Response>(() => {}))] });

    expect(await screen.findByText('Loading the scorecard…')).toBeInTheDocument();
  });

  it('submits, returns to the Application screen and says so', async () => {
    const { user, kit } = show();
    await screen.findByRole('group', { name: 'React experience' });

    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Submit scorecard' }));

    expect(await screen.findByText('Scorecard submitted.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 2, name: 'Application #A-0001 · [Masked profile]' })).toBeInTheDocument();
    expect(kit.requests.find((r) => r.url === SUBMIT_URL)?.body).toEqual({
      interviewDate: '2026-12-05',
      replaces: null,
      findings: [
        { criterionId: 'c-1', finding: 'Met', note: 'Talked through six years of services in C#.' },
        { criterionId: 'c-2', finding: 'StillUnclear', note: '' },
        { criterionId: 'c-3', finding: 'NotCovered', note: '' },
      ],
    });
    const scorecards = await screen.findByRole('region', { name: 'Scorecards' });
    expect(await within(scorecards).findByRole('link', { name: /^Sena Specialist/ })).toHaveTextContent('1 met · 0 not met · 1 still unclear · 1 not covered');
    expect(within(scorecards).getByRole('link', { name: 'Replace my scorecard' })).toBeInTheDocument();
  });

  it('preselects Not covered for every criterion, so an untouched form submits Not covered for each (VERIFY r1 F-1)', async () => {
    const { user, kit } = show();
    await screen.findByRole('group', { name: 'React experience' });

    for (const name of ['5+ years of backend development in C#', 'Kubernetes in production', 'React experience']) {
      const radios = within(block(name)).getAllByRole('radio');
      expect(radios.filter((r) => (r as HTMLInputElement).checked).map((r) => r.closest('label')!.textContent)).toEqual(['Not covered']);
    }
    await user.click(screen.getByRole('button', { name: 'Submit scorecard' }));

    expect(await screen.findByText('Scorecard submitted.')).toBeInTheDocument();
    expect(kit.requests.find((r) => r.url === SUBMIT_URL)?.body).toEqual({
      interviewDate: '2026-12-05',
      replaces: null,
      findings: [
        { criterionId: 'c-1', finding: 'NotCovered', note: '' },
        { criterionId: 'c-2', finding: 'NotCovered', note: '' },
        { criterionId: 'c-3', finding: 'NotCovered', note: '' },
      ],
    });
  });

  it('links a finding the server refuses to its first choice', async () => {
    const { user } = show(sena, {
      before: [http.post(SUBMIT_URL, () => problem(400, 'validation', { 'findings[2].Finding': ['scorecard.finding-required'] }))],
    });
    await screen.findByRole('group', { name: 'React experience' });

    await user.click(screen.getByRole('button', { name: 'Submit scorecard' }));

    const summary = await screen.findByRole('alert');
    expect(within(summary).getAllByRole('link').map((link) => link.textContent)).toEqual(['React experience: Choose a finding.']);
    expect(within(block('React experience')).getByRole('radiogroup', { name: 'Finding' })).toHaveAccessibleDescription('Choose a finding.');
    await user.click(within(summary).getByRole('link', { name: 'React experience: Choose a finding.' }));
    expect(document.activeElement).toBe(within(block('React experience')).getByRole('radio', { name: 'Met' }));
  });

  it('summarizes the errors at the top with focus there, each linked to its field', async () => {
    const { user, kit } = show();
    await screen.findByRole('group', { name: 'React experience' });

    await user.click(within(block('5+ years of backend development in C#')).getByRole('radio', { name: 'Not met' }));
    await user.type(within(block('5+ years of backend development in C#')).getByRole('textbox', { name: 'Note' }), 'Too short');
    await user.click(within(block('Kubernetes in production')).getByRole('radio', { name: 'Met' }));
    await user.click(screen.getByRole('button', { name: 'Submit scorecard' }));

    const summary = await screen.findByRole('alert');
    await waitFor(() => expect(document.activeElement).toBe(summary));
    expect(summary).toHaveTextContent('The scorecard was not submitted. Check these fields:');
    expect(within(summary).getAllByRole('link').map((link) => link.textContent)).toEqual([
      '5+ years of backend development in C#: Write between 10 and 1000 characters.',
      'Kubernetes in production: Write a note for Met or Not met.',
    ]);

    const note = within(block('5+ years of backend development in C#')).getByRole('textbox', { name: 'Note' });
    expect(note).toHaveAttribute('aria-invalid', 'true');
    expect(note).toHaveAccessibleDescription(expect.stringContaining('Write between 10 and 1000 characters.'));

    await user.click(within(summary).getByRole('link', { name: '5+ years of backend development in C#: Write between 10 and 1000 characters.' }));
    expect(document.activeElement).toBe(note);
    expect(kit.view.scorecards).toEqual([]);
  });

  it('refuses an interview date in the future or more than 90 days back', async () => {
    const { user } = show();
    await screen.findByRole('group', { name: 'React experience' });

    await fill(user);
    const date = screen.getByLabelText('Interview date');
    await user.clear(date);
    await user.type(date, '2026-09-05');
    await user.click(screen.getByRole('button', { name: 'Submit scorecard' }));

    const summary = await screen.findByRole('alert');
    expect(summary).toHaveTextContent('Interview date: Choose a date from today back to 90 days ago.');
    expect(date).toHaveAttribute('aria-invalid', 'true');
    expect(date).toHaveAccessibleDescription('Today or up to 90 days back. Choose a date from today back to 90 days ago.');
  });

  it('asks before replacing one’s own scorecard; cancelling sends nothing, confirming names the one it replaces', async () => {
    const kit = aKit({
      overrides: {
        scorecards: [{ id: 'sc-9', author: 'Sena Specialist', mine: true, interviewDate: '2026-12-04', submittedAt: '2026-12-04T15:00:00Z', met: 0, notMet: 0, stillUnclear: 3, notCovered: 0 }],
        myScorecardId: 'sc-9',
      },
    });
    const { user, kit: organization } = show(sena, { kit });
    await screen.findByRole('group', { name: 'React experience' });

    await fill(user);
    const submit = screen.getByRole('button', { name: 'Submit scorecard' });
    await user.click(submit);
    const dialog = await screen.findByRole('dialog', { name: `Replace your scorecard of ${day('2026-12-04')}?` });
    expect(dialog).toHaveTextContent('The earlier one stays on record.');
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(document.activeElement).toBe(submit);
    expect(organization.requests.filter((r) => r.url === SUBMIT_URL)).toEqual([]);

    await user.click(submit);
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Replace' }));
    expect(await screen.findByText('Scorecard submitted.')).toBeInTheDocument();
    expect(organization.requests.find((r) => r.url === SUBMIT_URL)?.body).toMatchObject({ replaces: 'sc-9' });
  });

  it('says Submitting… while it saves and ignores a second press', async () => {
    let calls = 0;
    let release = () => {};
    const answered = new Promise<void>((resolve) => (release = resolve));
    const { user } = show(sena, {
      before: [
        http.post(SUBMIT_URL, async () => {
          calls++;
          await answered;
          return problem(500, 'server');
        }),
      ],
    });
    await screen.findByRole('group', { name: 'React experience' });
    await fill(user);

    await user.click(screen.getByRole('button', { name: 'Submit scorecard' }));
    const saving = screen.getByRole('button', { name: 'Submitting…' });
    expect(saving).toHaveAttribute('aria-busy', 'true');
    await user.click(saving);
    release();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('The scorecard could not be submitted. Try again.');
    await waitFor(() => expect(document.activeElement).toBe(alert));
    expect(calls).toBe(1);
    expect(screen.getByRole('button', { name: 'Submit scorecard' })).toBeInTheDocument();
  });

  it.each([
    ['kit.archived', 'The application is archived. Nothing was recorded.', false],
    ['kit.retention-ended', 'The retention period has ended. Nothing was recorded.', false],
    ['kit.changed', 'The criteria or your scorecard changed meanwhile. Nothing was recorded. Reload to see the current scorecard form.', true],
  ])('shows the refusal %s', async (code, text, reload) => {
    const { user, kit } = show(sena, { before: [http.post(SUBMIT_URL, () => problem(409, code))] });
    await screen.findByRole('group', { name: 'React experience' });
    await fill(user);

    await user.click(screen.getByRole('button', { name: 'Submit scorecard' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(text);
    expect(screen.queryByRole('button', { name: 'Submit scorecard' })).toBeNull();
    const button = screen.queryByRole('button', { name: 'Reload' });
    expect(button !== null).toBe(reload);
    if (button) {
      const reads = kit.requests.filter((r) => r.method === 'GET').length;
      await user.click(button);
      await waitFor(() => expect(kit.requests.filter((r) => r.method === 'GET').length).toBe(reads + 1));
    }
  });

  it('shows no form once the application is archived, or after the retention end', async () => {
    show(sena, { kit: { ...aKit(), archived: true } });
    expect(await screen.findByText('The application is archived, so no scorecard can be recorded.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Submit scorecard' })).toBeNull();
  });

  it('shows the retention end in place of the form', async () => {
    show(sena, { kit: { ...aKit(), retentionEnded: true } });
    expect(await screen.findByText('Retention period ended — the interview kit and scorecards are no longer shown')).toBeInTheDocument();
    expect(document.querySelector('.scorecard-fieldset')).toBeNull();
  });

  it('lets the position’s Hiring Manager record a scorecard', async () => {
    const { user, kit } = show(hilal);
    await screen.findByRole('group', { name: 'React experience' });
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Submit scorecard' }));

    expect(await screen.findByText('Scorecard submitted.')).toBeInTheDocument();
    expect(kit.requests.filter((r) => r.url === SUBMIT_URL)).toHaveLength(1);
  });

  it('shows not found for an unknown application', async () => {
    show(sena, { before: [http.get(`${APPLICATIONS_URL}/app-1/interview-kit`, () => problem(404, 'not-found'))] });
    expect(await screen.findByText('This scorecard or application was not found.')).toBeInTheDocument();
  });

  it('shows the no-permission state', async () => {
    show(ada, { before: [http.get(`${APPLICATIONS_URL}/app-1/interview-kit`, () => problem(403, 'forbidden'))] });
    expect(await screen.findByText('You do not have permission to see this scorecard.')).toBeInTheDocument();
  });

  it('shows the error state and retries', async () => {
    let calls = 0;
    const { user } = show(sena, {
      before: [http.get(`${APPLICATIONS_URL}/app-1/interview-kit`, () => (++calls === 1 ? problem(500, 'server') : undefined))],
    });

    expect(await screen.findByText('The scorecard could not be loaded.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('group', { name: 'React experience' })).toBeInTheDocument();
  });

  it('works in Turkish', async () => {
    const { i18n, container } = show();
    await i18n.changeLanguage('tr');

    expect(await screen.findByRole('heading', { level: 2, name: 'Mülakat değerlendirme formu · Başvuru #A-0001 · [Maskelenmiş profil]' })).toBeInTheDocument();
    const kubernetes = await screen.findByRole('group', { name: 'Kubernetes in production' });
    const finding = within(kubernetes).getByRole('radiogroup', { name: 'Bulgu' });
    expect(within(finding).getAllByRole('radio').map((r) => r.closest('label')!.textContent)).toEqual(['Karşılıyor', 'Karşılamıyor', 'Hâlâ belirsiz', 'Konuşulmadı']);
    expect(document.querySelector('.scorecard-reminder')).toHaveTextContent(
      /^Mülakatın kriter hakkında gösterdiğini yazın; kişinin kimliği, sağlığı ya da özel hayatı hakkında değil\.$/,
    );
    expect(screen.getByLabelText('Mülakat tarihi')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Formu gönder' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Başvuruya dön' })).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
  });
});

describe('A submitted scorecard, read-only (spec 0018, AC-7, AC-8, AC-10)', () => {
  it('shows the same blocks without inputs: criterion, type, verdict, questions, finding badge and note', async () => {
    const { container } = show(hilal, { route: '/applications/app-1/scorecards/sc-1' });

    expect(await screen.findByRole('heading', { level: 2, name: 'Interview scorecard · Application #A-0001 · [Masked profile]' })).toBeInTheDocument();
    const when = new Intl.DateTimeFormat('en', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date('2026-12-03T15:00:00Z'));
    expect(await screen.findByText(`Hilal Hiring · interviewed ${day('2026-12-03')} · submitted ${when}`)).toBeInTheDocument();
    const blocks = screen.getAllByRole('listitem').filter((item) => item.classList.contains('scorecard-block'));
    expect(blocks.map((b) => b.getAttribute('aria-label'))).toEqual(['5+ years of backend development in C#', 'Kubernetes in production', 'React experience']);
    expect(blocks.map((b) => b.querySelector('.finding-badge')?.textContent)).toEqual(['Met', 'Still unclear', 'Not covered']);
    expect(blocks.map((b) => b.querySelector('.finding-badge')?.className)).toEqual([
      'finding-badge finding-badge-Met',
      'finding-badge finding-badge-StillUnclear',
      'finding-badge finding-badge-NotCovered',
    ]);
    expect(blocks[0]).toHaveTextContent('Note: Talked through six years of services in C#.');
    expect(blocks[1]).toHaveTextContent('No note.');
    await waitFor(() => expect(blocks[1].querySelector('.verdict-pill')).toHaveTextContent('Uncertain'));
    expect(blocks[1]).toHaveTextContent(QUESTION.question);
    expect(screen.queryByRole('radio')).toBeNull();
    expect(screen.queryByRole('textbox')).toBeNull();
    expect(screen.queryByRole('button', { name: /Submit/ })).toBeNull();
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('opens from the Scorecards section', async () => {
    const kit = aKit({
      overrides: { scorecards: [{ id: 'sc-1', author: 'Hilal Hiring', mine: false, interviewDate: '2026-12-03', submittedAt: '2026-12-03T15:00:00Z', met: 1, notMet: 0, stillUnclear: 1, notCovered: 1 }] },
    });
    const { user } = show(sena, { kit, route: '/applications/app-1' });

    await user.click(await screen.findByRole('link', { name: /^Hilal Hiring/ }));
    expect(await screen.findByText('Note: Talked through six years of services in C#.')).toBeInTheDocument();
    await user.click(screen.getByRole('link', { name: 'Back to the application' }));
    expect(await screen.findByRole('region', { name: /^Interview kit/ })).toBeInTheDocument();
  });

  it('shows not found for an unknown scorecard', async () => {
    show(sena, { route: '/applications/app-1/scorecards/sc-404' });
    expect(await screen.findByText('This scorecard or application was not found.')).toBeInTheDocument();
  });

  it('shows the finding badges in Turkish', async () => {
    const { i18n } = show(sena, { route: '/applications/app-1/scorecards/sc-1' });
    await i18n.changeLanguage('tr');

    await screen.findByText('Not: Talked through six years of services in C#.');
    expect(Array.from(document.querySelectorAll('.finding-badge'), (b) => b.textContent)).toEqual(['Karşılıyor', 'Hâlâ belirsiz', 'Konuşulmadı']);
    expect(screen.getAllByText('Not yok.')).toHaveLength(2);
  });
});

