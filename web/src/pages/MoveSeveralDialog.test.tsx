import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import { anApplication, aPosition, hilal, meReturns, mert, pipelineOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { ApplicationDetails } from './pipelineApi';
import { POSITIONS_URL } from './positionBadges';

const BULK_URL = `${POSITIONS_URL}/p-1/pipeline/moves`;
const pad = (n: number) => String(n).padStart(4, '0');
const day = (n: number) => `2026-11-${String(n).padStart(2, '0')}T09:00:00Z`;

const board: ApplicationDetails[] = [
  anApplication({ id: 'app-3', candidateBusinessId: 'A-0003', appliedAt: day(22), version: 33 }),
  anApplication({ id: 'app-1', candidateBusinessId: 'A-0001', appliedAt: day(20), version: 31 }),
  anApplication({ id: 'app-2', candidateBusinessId: 'A-0002', appliedAt: day(21), version: 32, retentionEnded: true }),
  anApplication({ id: 'app-4', candidateBusinessId: 'A-0004', stage: 'Interview', appliedAt: day(23), version: 34 }),
  anApplication({ id: 'app-5', candidateBusinessId: 'A-0005', stage: 'Outcome', appliedAt: day(24), version: 35 }),
];

function show({ user = sena as CurrentUser, applications = board, extra = [] as Parameters<typeof server.use> } = {}) {
  const organization = pipelineOrganization({ positions: [aPosition({ status: 'Open' })], applications });
  server.use(...extra, sessionContinues(), meReturns(user), ...organization.handlers);
  return { ...renderApp(undefined, { route: '/positions/p-1/pipeline' }), organization, user: userEvent.setup() };
}

async function openFrom(stage: string, options: Parameters<typeof show>[0] = {}) {
  const shown = show(options);
  const opener = await screen.findByRole('button', { name: `Move several from ${stage}` });
  await shown.user.click(opener);
  return { ...shown, opener, dialog: await screen.findByRole('dialog') };
}

const boxes = (dialog: HTMLElement) => within(dialog.querySelector<HTMLElement>('fieldset.move-several-applications')!).getAllByRole('checkbox');
const label = (box: HTMLElement) => box.closest('label')!.textContent;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Move several (spec 0020, AC-3, AC-5, AC-7)', () => {
  it.each([sena, mert])('offers $role Move several in the head of Screening, Interview and Offer when the column has an application, never on Outcome', async (user) => {
    show({ user, applications: [...board, anApplication({ id: 'app-6', candidateBusinessId: 'A-0006', stage: 'Offer', version: 36 })] });

    const screening = await screen.findByRole('region', { name: 'Screening, 3 applications' });
    expect(within(screening).getByRole('button', { name: 'Move several from Screening' })).toHaveTextContent('Move several');
    expect(within(screen.getByRole('region', { name: 'Interview, 1 application' })).getByRole('button', { name: 'Move several from Interview' })).toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'Offer, 1 application' })).getByRole('button', { name: 'Move several from Offer' })).toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'Outcome, 1 application' })).queryByRole('button')).not.toBeInTheDocument();
  });

  it('puts Move several in the column head beside the count, as the design reference (VERIFY round 1, F-2)', async () => {
    show();

    const screening = await screen.findByRole('region', { name: 'Screening, 3 applications' });
    const button = within(screening).getByRole('button', { name: 'Move several from Screening' });
    const head = button.closest('.pipeline-column-head');
    expect(head).not.toBeNull();
    expect(head!.parentElement).toBe(screening);
    expect(head!.firstElementChild).toBe(within(screening).getByRole('heading', { level: 3 }));
    // Title, count, then the button: the button follows the heading that ends with the count.
    expect(button.previousElementSibling).toBe(head!.firstElementChild);
    expect(head!.firstElementChild!.lastElementChild).toHaveClass('pipeline-column-count');
    expect(head!.firstElementChild!.lastElementChild).toHaveTextContent('3');
  });

  it('offers none on an empty column', async () => {
    show();

    const offer = await screen.findByRole('region', { name: 'Offer, 0 applications' });
    expect(within(offer).queryByRole('button')).not.toBeInTheDocument();
  });

  it('offers the Hiring Manager no Move several', async () => {
    show({ user: hilal });

    await screen.findByRole('region', { name: 'Screening, 3 applications' });
    expect(screen.queryByRole('button', { name: /Move several/ })).not.toBeInTheDocument();
  });

  it('lists the column oldest first as masked checkboxes, nothing ticked; a retention-ended row is unavailable and says why', async () => {
    const { dialog } = await openFrom('Screening');

    expect(dialog).toHaveAccessibleName('Move several — Screening → Interview');
    expect(within(dialog).getByRole('group', { name: 'Applications' })).toBeInTheDocument();
    const list = boxes(dialog);
    expect(list.map(label)).toEqual([
      '#A-0001 · [Masked profile] · Applied Nov 20, 2026',
      '#A-0002 · [Masked profile] · Applied Nov 21, 2026 — Retention period ended',
      '#A-0003 · [Masked profile] · Applied Nov 22, 2026',
    ]);
    expect(list.map((box) => (box as HTMLInputElement).checked)).toEqual([false, false, false]);
    expect(list[1]).toBeDisabled();
    expect(within(dialog).getByText('0 selected (at most 50)')).toHaveAttribute('aria-live', 'polite');
    expect(within(dialog).getByText('Tick at least one application.')).toBeInTheDocument();
    const move = within(dialog).getByRole('button', { name: 'Move 0 applications' });
    expect(move).toHaveAttribute('aria-disabled', 'true');
    expect(move).toHaveAccessibleDescription('Tick at least one application.');
    expect(within(dialog).getByRole('group', { name: 'Reason' })).toBeInTheDocument();
    expect(within(dialog).getByLabelText('Note (optional)')).toBeInTheDocument();
    expect(screen.queryByText(/Ayşe|@acme/)).not.toBeInTheDocument();
  });

  it('refuses to send with nothing ticked, at the list', async () => {
    const { organization, user, dialog } = await openFrom('Screening');

    await user.click(within(dialog).getByRole('button', { name: 'Move 0 applications' }));

    expect(within(dialog).getByText('Tick at least one application.')).toHaveClass('field-error');
    expect(organization.requests).toEqual([]);
  });

  it('moves the ticked applications with one reason and note: the dialog closes, the board shows the new columns, the result is announced and focus goes to the heading', async () => {
    const { organization, user, dialog } = await openFrom('Screening');

    const list = boxes(dialog);
    await user.click(list[2]);
    await user.click(list[0]);
    expect(within(dialog).getByText('2 selected (at most 50)')).toBeInTheDocument();
    await user.click(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' }));
    await user.type(within(dialog).getByLabelText('Note (optional)'), 'Both meet every must-have criterion.');
    await user.click(within(dialog).getByRole('button', { name: 'Move 2 applications' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests).toEqual([
      {
        path: BULK_URL,
        body: {
          fromStage: 'Screening',
          items: [
            { applicationId: 'app-1', version: 31 },
            { applicationId: 'app-3', version: 33 },
          ],
          reason: 'MeetsMustHaves',
          note: 'Both meet every must-have criterion.',
        },
      },
    ]);
    expect(screen.getByText('2 applications moved to Interview.').closest('[role="status"]')).toHaveAttribute('aria-live', 'polite');
    await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: 'Backend Developer — POZ-2026-001' })).toHaveFocus());
    expect(await screen.findByRole('region', { name: 'Interview, 3 applications' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Screening, 1 application' })).toBeInTheDocument();
    const moved = organization.rows().find((row) => row.id === 'app-1')!;
    expect(moved.history.at(-1)).toMatchObject({ action: 'Moved', moveReason: 'MeetsMustHaves', batchSize: 2 });
  });

  it('Select all ticks the first 50 available, oldest first; then the limit is reached and further boxes are unavailable', async () => {
    const many = Array.from({ length: 52 }, (_, i) =>
      anApplication({ id: `app-${i + 1}`, candidateBusinessId: `A-${pad(i + 1)}`, appliedAt: new Date(Date.UTC(2026, 9, 1) + i * 3_600_000).toISOString(), version: 100 + i }),
    );
    many[0] = { ...many[0], retentionEnded: true };
    const { user, dialog } = await openFrom('Screening', { applications: many });

    const selectAll = within(dialog).getByRole('button', { name: 'Select all (ticks 50)' });
    await waitFor(() => expect(selectAll).toHaveFocus());
    await user.click(selectAll);

    const list = boxes(dialog);
    const ticked = list.filter((box) => (box as HTMLInputElement).checked);
    expect(ticked).toHaveLength(50);
    expect(label(ticked[0])).toMatch(/^#A-0002 /);
    expect(label(ticked[49])).toMatch(/^#A-0051 /);
    expect(list[51]).not.toBeChecked();
    expect(list[51]).toBeDisabled();
    expect(within(dialog).getByText('At most 50 at once.')).toBeInTheDocument();
    expect(within(dialog).getByText(/^50 selected \(at most 50\)/)).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Move 50 applications' })).not.toHaveAttribute('aria-disabled');

    await user.click(list[5]);
    expect(within(dialog).queryByText('At most 50 at once.')).not.toBeInTheDocument();
    expect(list[51]).toBeEnabled();
  });

  it('refuses a move without a reason at the reason group, and Other without a note at the note', async () => {
    const { organization, user, dialog } = await openFrom('Screening');

    await user.click(boxes(dialog)[0]);
    await user.click(within(dialog).getByRole('button', { name: 'Move 1 application' }));
    expect(await within(dialog).findByText('Choose a reason.')).toHaveClass('field-error');
    await waitFor(() => expect(within(dialog).getAllByRole('radio')[0]).toHaveFocus());

    await user.click(within(dialog).getByRole('radio', { name: 'Other' }));
    expect(within(dialog).getByLabelText('Note')).toBeRequired();
    await user.click(within(dialog).getByRole('button', { name: 'Move 1 application' }));
    expect(await within(dialog).findByText('Write a note: “Other” needs one.')).toHaveClass('field-error');
    await waitFor(() => expect(within(dialog).getByLabelText('Note')).toHaveFocus());
    expect(organization.rows().filter((row) => row.stage === 'Interview')).toHaveLength(1);
  });

  it('lists every refused application and why, focused and announced; nothing moved, the choices are kept, and Reload refreshes the list', async () => {
    const { organization, user, dialog } = await openFrom('Screening');
    const list = boxes(dialog);
    await user.click(list[0]);
    await user.click(list[2]);
    await user.click(within(dialog).getByRole('radio', { name: 'Points to clarify in an interview' }));
    // Meanwhile #A-0003 was moved on by someone else: the board the dialog was opened from is outdated.
    const row = organization.rows().find((r) => r.id === 'app-3')!;
    Object.assign(row, { stage: 'Interview', version: 40 });
    await user.click(within(dialog).getByRole('button', { name: 'Move 2 applications' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent('Nothing was moved. These applications could not move; untick them or reload:');
    expect(within(alert).getAllByRole('listitem').map((item) => item.textContent)).toEqual(['#A-0003 — changed meanwhile']);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(organization.rows().find((r) => r.id === 'app-1')!.stage).toBe('Screening');
    expect(boxes(dialog)[0]).toBeChecked();
    expect(within(dialog).getByRole('radio', { name: 'Points to clarify in an interview' })).toBeChecked();

    await user.click(within(dialog).getByRole('button', { name: 'Reload' }));
    // VERIFY round 1, F-1: the Reload button leaves with the refusal; focus stays in the dialog, on Select all.
    expect(within(dialog).getByRole('button', { name: /^Select all/ })).toHaveFocus();
    await waitFor(() => expect(boxes(dialog)).toHaveLength(2));
    expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument();
    expect(boxes(dialog)[0]).toBeChecked();
    expect(within(dialog).getByText('1 selected (at most 50)')).toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Move 1 application' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByText('1 application moved to Interview.')).toBeInTheDocument();
  });

  it.each([
    ['applications.archived', 'archived'],
    ['applications.not-in-stage', 'no longer in this stage'],
    ['applications.retention-ended', 'retention period ended'],
    ['applications.other-position', 'belongs to another position'],
  ])('names the refusal %s in words', async (code, words) => {
    const { user, dialog } = await openFrom('Screening', {
      extra: [http.post(BULK_URL, () => HttpResponse.json({ status: 409, code: 'applications.bulk-refused', refused: [{ applicationId: 'app-1', businessId: 'A-0001', code }] }, { status: 409 }))],
    });

    await user.click(boxes(dialog)[0]);
    await user.click(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' }));
    await user.click(within(dialog).getByRole('button', { name: 'Move 1 application' }));

    expect(within(await within(dialog).findByRole('alert')).getByRole('listitem')).toHaveTextContent(`#A-0001 — ${words}`);
  });

  it('names an application it may not see without a business id', async () => {
    const { user, dialog } = await openFrom('Screening', {
      extra: [
        http.post(BULK_URL, () =>
          HttpResponse.json({ status: 409, code: 'applications.bulk-refused', refused: [{ applicationId: 'app-1', businessId: null, code: 'applications.not-found' }] }, { status: 409 }),
        ),
      ],
    });

    await user.click(boxes(dialog)[0]);
    await user.click(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' }));
    await user.click(within(dialog).getByRole('button', { name: 'Move 1 application' }));

    expect(within(await within(dialog).findByRole('alert')).getByRole('listitem')).toHaveTextContent('An application you cannot see — not found');
  });

  it('shows the saving state on the busy button, which sends nothing more', async () => {
    let posts = 0;
    const { user, dialog } = await openFrom('Screening', {
      extra: [
        http.post(BULK_URL, async () => {
          posts += 1;
          await delay('infinite');
          return HttpResponse.json({});
        }),
      ],
    });

    await user.click(boxes(dialog)[0]);
    await user.click(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' }));
    await user.click(within(dialog).getByRole('button', { name: 'Move 1 application' }));

    const saving = await within(dialog).findByRole('button', { name: 'Moving…' });
    expect(saving).toHaveAttribute('aria-busy', 'true');
    // VERIFY round 1, Info-2: the dialog itself is marked busy while it saves.
    expect(dialog).toHaveAttribute('aria-busy', 'true');
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled();
    await user.click(saving);
    expect(posts).toBe(1);
  });

  it('announces a server error and keeps the choices', async () => {
    const { user, dialog } = await openFrom('Screening', { extra: [http.post(BULK_URL, () => problem(500, 'server-error'))] });

    await user.click(boxes(dialog)[0]);
    await user.click(within(dialog).getByRole('radio', { name: 'Meets the must-have criteria' }));
    await user.click(within(dialog).getByRole('button', { name: 'Move 1 application' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent('The applications could not be moved. Please try again.');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(boxes(dialog)[0]).toBeChecked();
  });

  it.each(['{Escape}', 'Cancel'])('closes with %s, moves nothing and returns focus to the column button', async (how) => {
    const { organization, user, opener } = await openFrom('Screening');

    if (how === 'Cancel') await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));
    else await user.keyboard(how);

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(opener).toHaveFocus());
    expect(organization.requests).toEqual([]);
  });

  it('works in Turkish', async () => {
    const { i18n, user, dialog, missingKeys } = await openFrom('Screening');
    await i18n.changeLanguage('tr');

    expect(dialog).toHaveAccessibleName('Toplu taşı — Ön değerlendirme → Mülakat');
    expect(within(dialog).getByRole('group', { name: 'Başvurular' })).toBeInTheDocument();
    expect(within(dialog).getByText(/Saklama süresi doldu/)).toBeInTheDocument();
    expect(within(dialog).getByText('0 seçili (en çok 50)')).toBeInTheDocument();
    await user.click(boxes(dialog)[0]);
    await user.click(within(dialog).getByRole('radio', { name: 'Olmazsa olmaz kriterleri karşılıyor' }));
    await user.click(within(dialog).getByRole('button', { name: '1 başvuruyu taşı' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByText('1 başvuru Mülakat aşamasına taşındı.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Ön değerlendirme aşamasından toplu taşı' })).toBeInTheDocument();
    expect(rawKeysIn(document.body)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });
});
