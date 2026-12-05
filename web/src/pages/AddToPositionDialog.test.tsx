import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { descriptionsAtFocus } from '../test/describedAtFocus';
import { aCandidate, aPosition, candidateOrganization, meReturns, positionOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { CANDIDATES_URL, type CandidateDetails } from './candidateApi';
import { POSITIONS_URL, type PositionDetails } from './positionBadges';

const positions: PositionDetails[] = [
  aPosition({ id: 'p-3', businessId: 'POZ-2026-003', title: 'Closed role', status: 'Closed' }),
  aPosition({ id: 'p-2', businessId: 'POZ-2026-002', title: 'Designer', status: 'Open' }),
  aPosition({ id: 'p-4', businessId: 'POZ-2026-004', title: 'Draft role', status: 'Draft' }),
  aPosition({ id: 'p-1', businessId: 'POZ-2026-001', title: 'Backend Developer', status: 'Open' }),
];

async function openDialog({ candidate = aCandidate(), list = positions, extra = [] }: { candidate?: CandidateDetails; list?: PositionDetails[]; extra?: Parameters<typeof server.use> } = {}) {
  const organization = candidateOrganization({ candidates: [candidate], positions: list });
  server.use(...extra, sessionContinues(), meReturns(sena), ...positionOrganization({ positions: list }).handlers, ...organization.handlers);
  const rendered = renderApp(undefined, { route: `/candidates/${candidate.id}` });
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: 'Add to position' });
  await user.click(opener);
  return { ...rendered, organization, user, opener, dialog: await screen.findByRole('dialog') };
}

describe('Add to position (spec 0010, AC-6, AC-10)', () => {
  it('lists only the Open positions by id and title, adds the chosen one, and shows it on the record', async () => {
    const { organization, user, dialog, opener } = await openDialog();

    expect(dialog).toHaveAccessibleName('Add A-0001 to a position');
    const group = await within(dialog).findByRole('group', { name: 'Open positions' });
    const choices = within(group).getAllByRole('radio');
    expect(choices.map((choice) => choice.closest('label')?.textContent)).toEqual(['POZ-2026-002 Designer', 'POZ-2026-001 Backend Developer']);
    await waitFor(() => expect(choices[0]).toHaveFocus());
    await user.click(within(group).getByRole('radio', { name: 'POZ-2026-001 Backend Developer' }));
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests).toEqual([{ method: 'POST', path: `${CANDIDATES_URL}/cand-1/applications`, body: { positionId: 'p-1' } }]);
    const applications = screen.getByRole('region', { name: 'Applications · 1 in total' });
    expect(within(applications).getByRole('link', { name: 'POZ-2026-001 Backend Developer' })).toBeInTheDocument();
    expect(within(applications).getByText('Screening')).toHaveClass('stage-badge');
    expect(screen.getByText('A-0001 added to POZ-2026-001.')).toBeInTheDocument();
    await waitFor(() => expect(opener).toHaveFocus());
  });

  it('works from the keyboard: arrows choose, Enter adds', async () => {
    const { organization, user, dialog } = await openDialog();
    const group = await within(dialog).findByRole('group', { name: 'Open positions' });
    await waitFor(() => expect(within(group).getAllByRole('radio')[0]).toHaveFocus());

    await user.keyboard(' ');
    await user.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests[0].body).toEqual({ positionId: 'p-2' });
  });

  it('asks for a choice when none is made, focusing the first choice once the error is shown', async () => {
    const { organization, user, dialog } = await openDialog();
    const group = await within(dialog).findByRole('group', { name: 'Open positions' });
    const first = within(group).getAllByRole('radio')[0];
    await waitFor(() => expect(first).toHaveFocus());
    const described = descriptionsAtFocus(first, group);

    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    expect(group).toHaveAccessibleDescription('Choose a position.');
    await waitFor(() => expect(first).toHaveFocus());
    expect(described.at(-1)).toBe('Choose a position.'); // read with the group as focus lands on it
    expect(organization.requests).toEqual([]);
  });

  it('says there is no open position and offers no Add', async () => {
    const { dialog } = await openDialog({ list: positions.filter((p) => p.status !== 'Open') });

    expect(await within(dialog).findByText('There is no open position. A position must be open before candidates can be added to it.')).toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Add' })).not.toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Close' })).toBeInTheDocument();
  });

  it('shows the loading state, then a load error with a retry', async () => {
    let calls = 0;
    let release = () => {};
    const held = new Promise<void>((resolve) => (release = resolve));
    const { user, dialog } = await openDialog({
      extra: [
        http.get(POSITIONS_URL, async () => {
          calls += 1;
          if (calls === 1) {
            await held;
            return HttpResponse.error();
          }
          return HttpResponse.json({ positions: [{ ...positions[1] }] });
        }),
      ],
    });

    expect(within(dialog).getByText('Loading the open positions…')).toBeInTheDocument();
    release();
    expect(await within(dialog).findByText('The open positions could not be loaded.')).toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Try again' }));

    expect(await within(dialog).findByRole('radio', { name: 'POZ-2026-002 Designer' })).toBeInTheDocument();
  });

  it.each([
    ['already applied', [{ id: 'app-1', positionId: 'p-2', positionBusinessId: 'POZ-2026-002', positionTitle: 'Designer', stage: 'Screening' as const, appliedAt: '2026-12-01T09:00:00Z' }], undefined, 'A-0001 has already applied to this position. Nothing was added.'],
    ['not open', [], 'applications.position-not-open', 'This position is no longer open. Nothing was added. Choose another one.'],
    ['not found', [], 'not-found', 'This position or candidate no longer exists. Nothing was added.'],
  ])('explains a refusal: %s, and keeps the dialog open', async (_, existing, code, text) => {
    const { user, dialog, organization } = await openDialog({ candidate: aCandidate({ applications: existing }) });
    if (code) server.use(http.post(`${CANDIDATES_URL}/:id/applications`, () => problem(code === 'not-found' ? 404 : 409, code)));

    await user.click(await within(dialog).findByRole('radio', { name: 'POZ-2026-002 Designer' }));
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(dialog).getByRole('button', { name: 'Add' })).toBeEnabled();
    expect(organization.rows()[0].applications).toEqual(existing);
  });

  it('explains a retention end passed meanwhile and offers no Add', async () => {
    const { user, dialog } = await openDialog();
    server.use(http.post(`${CANDIDATES_URL}/:id/applications`, () => problem(409, 'applications.retention-ended')));

    await user.click(await within(dialog).findByRole('radio', { name: 'POZ-2026-002 Designer' }));
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The retention period of A-0001 has ended, so they cannot be added. Nothing was added.');
    expect(within(dialog).queryByRole('button', { name: 'Add' })).not.toBeInTheDocument();
  });

  it('announces a server error', async () => {
    const { user, dialog } = await openDialog();
    server.use(http.post(`${CANDIDATES_URL}/:id/applications`, () => HttpResponse.error()));

    await user.click(await within(dialog).findByRole('radio', { name: 'POZ-2026-002 Designer' }));
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The candidate could not be added. Please try again.');
  });

  it('shows the saving state', async () => {
    const { user, dialog } = await openDialog();
    server.use(
      http.post(`${CANDIDATES_URL}/:id/applications`, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );

    await user.click(await within(dialog).findByRole('radio', { name: 'POZ-2026-002 Designer' }));
    await user.click(within(dialog).getByRole('button', { name: 'Add' }));

    const adding = await within(dialog).findByRole('button', { name: 'Adding…' });
    expect(adding).toBeDisabled();
    expect(adding).toHaveAttribute('aria-busy', 'true');
  });

  it('closes with Escape, changes nothing, and returns focus to the button that opened it', async () => {
    const { organization, user, opener, dialog } = await openDialog();
    await within(dialog).findByRole('group', { name: 'Open positions' });

    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await waitFor(() => expect(opener).toHaveFocus());
    expect(organization.requests).toEqual([]);
  });

  it('shows a title with markup as written', async () => {
    const { dialog } = await openDialog({ list: [aPosition({ id: 'p-9', businessId: 'POZ-2026-009', title: '<b>Bold</b> role', status: 'Open' })] });

    expect(await within(dialog).findByRole('radio', { name: 'POZ-2026-009 <b>Bold</b> role' })).toBeInTheDocument();
    expect(dialog.querySelector('b')).toBeNull();
  });

  it('works in Turkish', async () => {
    const { i18n, user, missingKeys } = await openDialog();
    await i18n.changeLanguage('tr');
    const dialog = screen.getByRole('dialog');

    expect(dialog).toHaveAccessibleName('A-0001 adayını bir pozisyona ekle');
    const group = await within(dialog).findByRole('group', { name: 'Açık pozisyonlar' });
    await user.click(within(dialog).getByRole('button', { name: 'Ekle' }));
    expect(group).toHaveAccessibleDescription('Bir pozisyon seçin.');
    await user.click(within(group).getByRole('radio', { name: 'POZ-2026-002 Designer' }));
    await user.click(within(dialog).getByRole('button', { name: 'Ekle' }));

    expect(await screen.findByText('A-0001, POZ-2026-002 pozisyonuna eklendi.')).toBeInTheDocument();
    expect(rawKeysIn(document.body)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });
});
