import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  aKit,
  aKitQuestion,
  aKitSuggestion,
  anApplication,
  assessedView,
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
import type { InterviewKitView } from './kitApi';
import { APPLICATIONS_URL } from './pipelineApi';

const ADD_URL = `${APPLICATIONS_URL}/app-1/interview-kit/questions`;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

function show({ kit = aKit() as InterviewKitView, before = [] as Parameters<typeof server.use> } = {}) {
  const organization = kitOrganization({ view: kit });
  const match = matchOrganization({ view: assessedView() });
  const pipeline = pipelineOrganization({ applications: [anApplication()] });
  server.use(sessionContinues(), meReturns(sena), ...before, ...organization.handlers, ...match.handlers, ...pipeline.handlers);
  const rendered = renderApp(undefined, { route: '/applications/app-1' });
  return { ...rendered, kit: organization, user: userEvent.setup() };
}

async function openAdd(user: ReturnType<typeof userEvent.setup>) {
  const opener = await screen.findByRole('button', { name: 'Add question' });
  await user.click(opener);
  const dialog = await screen.findByRole('dialog', { name: 'Add question' });
  return { opener, dialog };
}

const SUGGESTION = aKitSuggestion();

describe('Add question (spec 0018, AC-6, AC-10)', () => {
  it('opens with the criterion picker focused, every criterion offered, the counters and the privacy reminder', async () => {
    const { user, container } = show();
    const { dialog } = await openAdd(user);

    const picker = within(dialog).getByRole('combobox', { name: 'Criterion' });
    expect(document.activeElement).toBe(picker);
    expect(within(picker).getAllByRole('option').map((o) => o.textContent)).toEqual([
      'Choose a criterion',
      '5+ years of backend development in C#',
      'Kubernetes in production',
      'React experience',
    ]);
    expect(within(dialog).getByRole('textbox', { name: 'Question' })).toHaveAccessibleDescription('One line, 10 to 500 characters. 0 / 500 characters');
    expect(within(dialog).getByRole('textbox', { name: 'Listen for (optional)' })).toHaveAccessibleDescription(
      'What a good answer names. One line, 10 to 300 characters. 0 / 300 characters',
    );
    expect(dialog.querySelector('.question-privacy')).toHaveTextContent(/^Ask about the criterion, never about age, family, health, beliefs or origin\.$/);
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('adds a question to the chosen criterion, announces it and gives focus back to Add question', async () => {
    const { user, kit } = show();
    const { opener, dialog } = await openAdd(user);

    await user.selectOptions(within(dialog).getByRole('combobox', { name: 'Criterion' }), 'React experience');
    await user.type(within(dialog).getByRole('textbox', { name: 'Question' }), '  Which React state library did you use last?  ');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(kit.requests.at(-1)).toMatchObject({ url: ADD_URL, body: { criterionId: 'c-3', question: '  Which React state library did you use last?  ', listenFor: '' } });
    const items = within(screen.getByRole('list', { name: 'React experience' })).getAllByRole('listitem');
    expect(items[0]).toHaveTextContent('1. Which React state library did you use last?');
    expect(items[0]).toHaveTextContent('Added by Sena Specialist');
    expect(document.activeElement).toBe(opener);
    await waitFor(() => expect(document.querySelector('.kit-card')!.previousElementSibling).toHaveTextContent('Question added to the kit: Which React state library did you use last?'));
  });

  it('counts characters as the server does (code points, after trimming)', async () => {
    const { user } = show();
    const { dialog } = await openAdd(user);

    const thumbs = String.fromCodePoint(0x1f44d).repeat(3);
    await user.type(within(dialog).getByRole('textbox', { name: 'Question' }), `  ${thumbs}  `);
    expect(within(dialog).getByRole('textbox', { name: 'Question' })).toHaveAccessibleDescription('One line, 10 to 500 characters. 3 / 500 characters');
  });

  it.each([
    ['too short', 'Why?', '', 'question', 'Write between 10 and 500 characters.'],
    ['too long', 'a'.repeat(501), '', 'question', 'Write between 10 and 500 characters.'],
    ['a line break', 'Which clusters{Enter}did you run?', '', 'question', 'Write it on one line.'],
    ['a short listen-for line', 'Which clusters did you run?', 'Size', 'listenFor', 'Write between 10 and 300 characters.'],
  ])('shows %s at its field, linked and focused', async (_, question, listenFor, field, text) => {
    const { user, kit } = show();
    const { dialog } = await openAdd(user);

    await user.selectOptions(within(dialog).getByRole('combobox', { name: 'Criterion' }), 'Kubernetes in production');
    const box = within(dialog).getByRole('textbox', { name: 'Question' });
    if (question.length > 100) {
      box.focus();
      await user.paste(question);
    } else {
      await user.type(box, question);
    }
    if (listenFor) await user.type(within(dialog).getByRole('textbox', { name: 'Listen for (optional)' }), listenFor);
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    const input = within(dialog).getByRole('textbox', { name: field === 'question' ? 'Question' : 'Listen for (optional)' });
    await waitFor(() => expect(input).toHaveAttribute('aria-invalid', 'true'));
    expect(input).toHaveAccessibleDescription(expect.stringContaining(text));
    expect(document.activeElement).toBe(input);
    expect(kit.view.kitCount).toBe(0);
  });

  it('asks for a criterion when none was chosen', async () => {
    const { user } = show();
    const { dialog } = await openAdd(user);

    await user.type(within(dialog).getByRole('textbox', { name: 'Question' }), 'Which clusters did you run?');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    const picker = within(dialog).getByRole('combobox', { name: 'Criterion' });
    await waitFor(() => expect(picker).toHaveAccessibleDescription('Choose a criterion.'));
    expect(document.activeElement).toBe(picker);
  });

  it('says Saving… while it saves and ignores a second press', async () => {
    let calls = 0;
    let release = () => {};
    const answered = new Promise<void>((resolve) => (release = resolve));
    const { user } = show({
      before: [
        http.post(ADD_URL, async () => {
          calls++;
          await answered;
          return problem(500, 'server');
        }),
      ],
    });
    const { dialog } = await openAdd(user);
    await user.selectOptions(within(dialog).getByRole('combobox', { name: 'Criterion' }), 'Kubernetes in production');
    await user.type(within(dialog).getByRole('textbox', { name: 'Question' }), 'Which clusters did you run?');

    await user.click(within(dialog).getByRole('button', { name: 'Save' }));
    const saving = within(dialog).getByRole('button', { name: 'Saving…' });
    expect(saving).toHaveAttribute('aria-busy', 'true');
    await user.click(saving);
    release();

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The question could not be saved. Try again.');
    expect(calls).toBe(1);
    expect(within(dialog).getByRole('button', { name: 'Save' })).toBeInTheDocument();
  });

  it('says when the kit is full, keeping the form', async () => {
    const forty = Array.from({ length: 40 }, (_, index) => aKitQuestion({ id: `q-${index}`, question: `Question number ${index + 1} about clusters?` }));
    const { user } = show({ kit: aKit({ questions: forty }) });
    const { dialog } = await openAdd(user);

    await user.selectOptions(within(dialog).getByRole('combobox', { name: 'Criterion' }), 'Kubernetes in production');
    await user.type(within(dialog).getByRole('textbox', { name: 'Question' }), 'Which clusters did you run?');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent('The kit already holds 40 questions. Remove one before adding another.');
    expect(document.activeElement).toBe(alert);
    expect(within(dialog).getByRole('button', { name: 'Save' })).toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Reload' })).toBeNull();
  });

  it('offers Reload when the kit changed meanwhile, which closes the dialog and loads the kit again', async () => {
    const { user, kit } = show({ before: [http.post(ADD_URL, () => problem(409, 'kit.changed'))] });
    const { dialog } = await openAdd(user);
    await user.selectOptions(within(dialog).getByRole('combobox', { name: 'Criterion' }), 'Kubernetes in production');
    await user.type(within(dialog).getByRole('textbox', { name: 'Question' }), 'Which clusters did you run?');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The kit changed meanwhile. Nothing was saved. Reload to see the current kit.');
    const reads = kit.requests.filter((r) => r.method === 'GET').length;
    await user.click(within(dialog).getByRole('button', { name: 'Reload' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    await waitFor(() => expect(kit.requests.filter((r) => r.method === 'GET').length).toBe(reads + 1));
    await waitFor(() => expect(document.activeElement).toHaveTextContent(/^Interview kit/));
  });

  it('traps focus, closes on Escape without sending, and gives focus back', async () => {
    const { user, kit } = show();
    const { opener, dialog } = await openAdd(user);

    await user.tab({ shift: true });
    expect(dialog.contains(document.activeElement)).toBe(true);
    await user.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(document.activeElement).toBe(opener);
    expect(kit.requests.filter((r) => r.method === 'POST')).toEqual([]);
  });
});

describe('Edit and accept (spec 0018, AC-6, AC-10)', () => {
  it('starts from the engine’s words with the criterion read-only and accepts the edited question', async () => {
    const { user, kit } = show({ kit: aKit({ suggestions: [SUGGESTION] }) });

    await screen.findByText(SUGGESTION.question);
    await user.click(screen.getByRole('button', { name: 'Edit and accept question 1 for ‘Kubernetes in production’' }));
    const dialog = await screen.findByRole('dialog', { name: 'Edit and accept question' });
    expect(within(dialog).queryByRole('combobox')).toBeNull();
    expect(dialog).toHaveTextContent('CriterionKubernetes in production');
    const question = within(dialog).getByRole('textbox', { name: 'Question' });
    expect(question).toHaveValue(SUGGESTION.question);
    expect(document.activeElement).toBe(question);
    expect(within(dialog).getByRole('textbox', { name: 'Listen for' })).toHaveValue(SUGGESTION.listenFor);

    await user.clear(question);
    await user.type(question, 'How did you roll out a change to the payment cluster?');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(kit.requests.at(-1)).toMatchObject({
      url: '/api/v1/interview-question-suggestions/s-1/accept',
      body: { question: 'How did you roll out a change to the payment cluster?', listenFor: SUGGESTION.listenFor },
    });
    const items = within(screen.getByRole('list', { name: 'Kubernetes in production' })).getAllByRole('listitem');
    expect(items[0]).toHaveTextContent('How did you roll out a change to the payment cluster?');
    expect(items[0]).toHaveTextContent('From engine suggestion, edited');
    await waitFor(() => expect(document.activeElement).toHaveAccessibleName('Remove question 1 for ‘Kubernetes in production’'));
  });

  it('requires the listen-for line when editing', async () => {
    const { user } = show({ kit: aKit({ suggestions: [SUGGESTION] }) });

    await screen.findByText(SUGGESTION.question);
    await user.click(screen.getByRole('button', { name: 'Edit and accept question 1 for ‘Kubernetes in production’' }));
    const dialog = await screen.findByRole('dialog');
    await user.clear(within(dialog).getByRole('textbox', { name: 'Listen for' }));
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    const listen = within(dialog).getByRole('textbox', { name: 'Listen for' });
    await waitFor(() => expect(listen).toHaveAttribute('aria-invalid', 'true'));
    expect(listen).toHaveAccessibleDescription(expect.stringContaining('Write between 10 and 300 characters.'));
  });

  it.each([
    ['kit.decided', 'This suggestion was already decided. Nothing was saved. Reload to see the current kit.'],
    ['kit.replaced', 'This suggestion was replaced by newer suggestions. Nothing was saved. Reload to see them.'],
    ['kit.archived', 'The application is archived. Nothing was saved.'],
    ['kit.retention-ended', 'The retention period has ended. Nothing was saved.'],
  ])('shows the refusal %s with Reload', async (code, text) => {
    const { user } = show({ kit: aKit({ suggestions: [SUGGESTION] }), before: [http.post('/api/v1/interview-question-suggestions/:sid/accept', () => problem(409, code))] });

    await screen.findByText(SUGGESTION.question);
    await user.click(screen.getByRole('button', { name: 'Edit and accept question 1 for ‘Kubernetes in production’' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(text);
    expect(within(dialog).getByRole('button', { name: 'Reload' })).toBeInTheDocument();
    expect(within(dialog).queryByRole('textbox')).toBeNull();
  });

  it('works in Turkish', async () => {
    const { user, i18n, container } = show({ kit: aKit({ suggestions: [SUGGESTION] }) });
    await i18n.changeLanguage('tr');

    await screen.findByText(SUGGESTION.question);
    await user.click(screen.getByRole('button', { name: '‘Kubernetes in production’ için 1. soruyu düzenleyip kabul et' }));
    const dialog = await screen.findByRole('dialog', { name: 'Soruyu düzenleyip kabul et' });
    expect(within(dialog).getByRole('textbox', { name: 'Soru' })).toBeInTheDocument();
    expect(within(dialog).getByRole('textbox', { name: 'Dinlenecek' })).toBeInTheDocument();
    expect(dialog.querySelector('.question-privacy')).toHaveTextContent(/^Kriteri sorun; yaş, aile, sağlık, inanç ya da köken hakkında asla soru sormayın\.$/);
    expect(within(dialog).getByRole('button', { name: 'Kaydet' })).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
  });
});
