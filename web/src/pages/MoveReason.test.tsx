import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { anApplication, meReturns, pipelineOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { APPLICATIONS_URL, type ApplicationDetails } from './pipelineApi';

const NOTE = 'Clear answers on the system design questions.';

async function openForward(button = 'Move to Interview', { application = anApplication(), extra = [] as Parameters<typeof server.use> } = {}) {
  const organization = pipelineOrganization({ applications: [application] });
  server.use(...extra, sessionContinues(), meReturns(sena), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/applications/app-1' });
  const user = userEvent.setup();
  await user.click(await screen.findByRole('button', { name: button }));
  const dialog = await screen.findByRole('dialog');
  return { ...rendered, organization, user, dialog };
}

const heading = () => screen.getByRole('heading', { name: 'Application #A-0001 · [Masked profile]', level: 2 });
const historyLines = () => within(screen.getByRole('region', { name: 'History' })).getAllByRole('listitem');

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Forward move with a reason (spec 0020, AC-1, AC-2, AC-7)', () => {
  it('asks for a reason from the target stage list, none chosen, and an optional note; the move records both and the history shows them', async () => {
    const { organization, user, dialog } = await openForward();

    expect(dialog).toHaveAccessibleName('Move to Interview');
    expect(dialog).toHaveTextContent('Screening → Interview');
    const group = within(dialog).getByRole('group', { name: 'Reason' });
    const radios = within(group).getAllByRole('radio');
    expect(radios.map((radio) => radio.closest('label')!.textContent)).toEqual(['Meets the must-have criteria', 'Points to clarify in an interview', 'Other']);
    expect(radios.every((radio) => !(radio as HTMLInputElement).checked)).toBe(true);
    await waitFor(() => expect(radios[0]).toHaveFocus());
    const note = within(dialog).getByLabelText('Note (optional)');
    expect(note).not.toBeRequired();
    expect(note).toHaveAccessibleDescription('Write about the decision, not about the person’s identity. 0 / 1000 characters');
    expect(within(dialog).queryByLabelText('Rationale')).not.toBeInTheDocument();

    await user.click(radios[0]);
    await user.type(note, NOTE);
    expect(within(dialog).getByText(`${NOTE.length} / 1000 characters`)).toHaveAttribute('aria-live', 'polite');
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests).toEqual([
      { path: `${APPLICATIONS_URL}/app-1/moves`, body: { toStage: 'Interview', reason: 'MeetsMustHaves', rationale: NOTE, version: 11 } },
    ]);
    await waitFor(() => expect(heading()).toHaveFocus());
    expect(screen.getByText('Moved to Interview.')).toBeInTheDocument();
    const last = historyLines().at(-1)!;
    expect(last.querySelector('.history-action')).toHaveTextContent(/^Moved Screening → Interview — Meets the must-have criteria$/);
    expect(last.querySelector('.history-rationale')).toHaveTextContent(NOTE);
  });

  it('moves without a note: the history line shows the reason and no note', async () => {
    const { organization, user, dialog } = await openForward();

    await user.click(within(dialog).getByRole('radio', { name: 'Points to clarify in an interview' }));
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests[0].body).toEqual({ toStage: 'Interview', reason: 'PointsToClarify', rationale: '', version: 11 });
    const last = historyLines().at(-1)!;
    expect(last.querySelector('.history-action')).toHaveTextContent('Moved Screening → Interview — Points to clarify in an interview');
    expect(last.querySelector('.history-rationale')).toBeNull();
  });

  it.each([
    ['Interview', 'Move to Offer', ['Positive interview assessment', 'References checked', 'Other']],
    ['Offer', 'Move to Outcome', ['Offer accepted', 'Hiring process completed', 'Other']],
  ] as const)('offers the reasons of the target stage after %s', async (stage, button, reasons) => {
    const { dialog } = await openForward(button, { application: anApplication({ stage }) });

    expect(within(dialog).getAllByRole('radio').map((radio) => radio.closest('label')!.textContent)).toEqual(reasons);
  });

  it('refuses a move without a reason at the reason group, which gets focus; nothing changes', async () => {
    const { organization, user, dialog } = await openForward();

    await user.type(within(dialog).getByLabelText('Note (optional)'), NOTE);
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    expect(await within(dialog).findByText('Choose a reason.')).toHaveClass('field-error');
    const group = within(dialog).getByRole('group', { name: 'Reason' });
    expect(group).toHaveAttribute('aria-invalid', 'true');
    expect(group).toHaveAccessibleDescription('Choose a reason.');
    await waitFor(() => expect(within(group).getAllByRole('radio')[0]).toHaveFocus());
    expect(organization.rows()[0].stage).toBe('Screening');

    await user.click(within(group).getByRole('radio', { name: 'Meets the must-have criteria' }));
    expect(within(dialog).queryByText('Choose a reason.')).not.toBeInTheDocument();
  });

  it('makes the note required once Other is chosen, and refuses Other without a note at the note', async () => {
    const { organization, user, dialog } = await openForward();

    await user.click(within(dialog).getByRole('radio', { name: 'Other' }));
    const note = within(dialog).getByLabelText('Note');
    expect(note).toBeRequired();
    expect(within(dialog).queryByLabelText('Note (optional)')).not.toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    expect(await within(dialog).findByText('Write a note: “Other” needs one.')).toHaveClass('field-error');
    expect(note).toHaveAttribute('aria-invalid', 'true');
    expect(note).toHaveAccessibleDescription(expect.stringContaining('Write a note: “Other” needs one.'));
    await waitFor(() => expect(note).toHaveFocus());
    expect(organization.rows()[0].stage).toBe('Screening');

    await user.type(note, NOTE);
    expect(note).not.toHaveAttribute('aria-invalid');
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(historyLines().at(-1)!.querySelector('.history-action')).toHaveTextContent('Moved Screening → Interview — Other');
  });

  it.each([
    ['123456789', 'Write at least 10 characters.'],
    ['x'.repeat(1001), 'Write at most 1000 characters.'],
  ])('refuses a written note out of bounds (%#) at the note', async (text, message) => {
    const { organization, user, dialog } = await openForward();

    await user.click(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' }));
    fireEvent.change(within(dialog).getByLabelText('Note (optional)'), { target: { value: text } });
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    expect(await within(dialog).findByText(message)).toHaveClass('field-error');
    await waitFor(() => expect(within(dialog).getByLabelText('Note (optional)')).toHaveFocus());
    expect(organization.rows()[0].stage).toBe('Screening');
  });

  it('shows the saving state on the busy button', async () => {
    const { user, dialog } = await openForward('Move to Interview', {
      extra: [
        http.post(`${APPLICATIONS_URL}/:id/moves`, async () => {
          await delay('infinite');
          return HttpResponse.json({});
        }),
      ],
    });

    await user.click(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' }));
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    const saving = await within(dialog).findByRole('button', { name: 'Moving…' });
    expect(saving).toHaveAttribute('aria-busy', 'true');
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled();
  });

  it.each([
    ['applications.changed', 'The application was changed meanwhile. Reload to see its current state.'],
    ['applications.archived', 'The application is archived; restore it first.'],
    ['applications.retention-ended', 'The candidate’s retention period has ended; the application can only be archived.'],
    ['applications.stage-transition', 'This move is not allowed from the application’s current stage.'],
  ])('announces the refusal %s with Reload', async (code, message) => {
    const { user, dialog } = await openForward('Move to Interview', { extra: [http.post(`${APPLICATIONS_URL}/:id/moves`, () => problem(409, code))] });

    await user.click(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' }));
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(message);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(dialog).getByRole('button', { name: 'Reload' })).toBeInTheDocument();
  });

  it('announces a server error and keeps the chosen reason and note', async () => {
    const { user, dialog } = await openForward('Move to Interview', { extra: [http.post(`${APPLICATIONS_URL}/:id/moves`, () => problem(500, 'server-error'))] });

    await user.click(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' }));
    await user.type(within(dialog).getByLabelText('Note (optional)'), NOTE);
    await user.click(within(dialog).getByRole('button', { name: 'Move' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The decision could not be saved. Please try again.');
    expect(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' })).toBeChecked();
    expect(within(dialog).getByLabelText('Note (optional)')).toHaveValue(NOTE);
  });

  it('works in Turkish', async () => {
    const { i18n, user, dialog, missingKeys } = await openForward();
    await i18n.changeLanguage('tr');

    const group = within(dialog).getByRole('group', { name: 'Neden' });
    expect(within(group).getAllByRole('radio').map((radio) => radio.closest('label')!.textContent)).toEqual([
      'Olmazsa olmaz kriterleri karşılıyor',
      'Mülakatta netleşecek noktalar var',
      'Diğer',
    ]);
    expect(within(dialog).getByLabelText('Not (isteğe bağlı)')).toBeInTheDocument();
    await user.click(within(group).getByRole('radio', { name: 'Diğer' }));
    expect(within(dialog).getByLabelText('Not')).toBeRequired();
    await user.click(within(dialog).getByRole('button', { name: 'Taşı' }));
    expect(await within(dialog).findByText('Bir not yazın: “Diğer” not ister.')).toBeInTheDocument();
    expect(rawKeysIn(document.body)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });
});

describe('History with move reasons (spec 0020, AC-1, AC-4)', () => {
  const lines: ApplicationDetails['history'] = [
    { at: '2026-12-01T09:00:00Z', actorName: 'Sena Specialist', action: 'Added', fromStage: null, toStage: 'Screening', archiveReason: null, rationale: null },
    { at: '2026-12-02T09:00:00Z', actorName: 'Mert Manager', action: 'Moved', fromStage: 'Screening', toStage: 'Interview', archiveReason: null, rationale: 'An older move, written before reasons.' },
    { at: '2026-12-03T09:00:00Z', actorName: 'Mert Manager', action: 'Moved', fromStage: 'Interview', toStage: 'Offer', archiveReason: null, rationale: null, moveReason: 'InterviewPositive', batchSize: 3 },
    { at: '2026-12-04T09:00:00Z', actorName: 'Sena Specialist', action: 'Moved', fromStage: 'Offer', toStage: 'Interview', archiveReason: null, rationale: 'Back for a second interview round.' },
  ];

  it('reads a forward move with its reason and batch, an older move and a step back as before', async () => {
    const organization = pipelineOrganization({ applications: [anApplication({ stage: 'Interview', history: lines })] });
    server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
    renderApp(undefined, { route: '/applications/app-1' });

    const region = await screen.findByRole('region', { name: 'History' });
    const actions = [...region.querySelectorAll('.history-action')].map((line) => line.textContent);
    expect(actions).toEqual([
      'Added in Screening',
      'Moved Screening → Interview',
      'Moved Interview → Offer — Positive interview assessment · in a batch of 3',
      'Moved Offer → Interview',
    ]);
    expect(within(region).getAllByRole('listitem')[2].querySelector('.history-rationale')).toBeNull();
  });
});
