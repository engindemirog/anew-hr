import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { aPosition, aSuggestion, aSuggestionRun, meReturns, positionOrganization, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { SuggestionRun } from './criteriaSuggestionApi';
import { POSITIONS_URL } from './positionBadges';

const URL = `${POSITIONS_URL}/p-1/criteria-suggestions`;

function show(latest: SuggestionRun, nextRuns: SuggestionRun[] = []) {
  const organization = positionOrganization({ positions: [aPosition()], suggestions: { 'p-1': latest }, nextRuns });
  server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/positions/p-1' });
  return { ...rendered, organization, user: userEvent.setup() };
}

const texts = () => Array.from(document.querySelectorAll('.suggestion-list .criterion-text'), (e) => e.textContent);

async function openFrom(latest: SuggestionRun, nextRuns: SuggestionRun[] = []) {
  const shown = show(latest, nextRuns);
  await waitFor(() => expect(texts()).toHaveLength(latest.pending.length));
  const opener = screen.getByRole('button', { name: 'Suggest from posting' });
  await shown.user.click(opener);
  return { ...shown, opener, dialog: await screen.findByRole('dialog') };
}

describe('Replace suggestions dialog (spec 0014, AC-6, AC-10)', () => {
  it('names how many undecided suggestions will be replaced, with focus on Cancel', async () => {
    const { dialog, container } = await openFrom(aSuggestionRun());

    expect(dialog).toHaveAccessibleName('Suggest again?');
    expect(within(dialog).getByText('3 suggestions not yet reviewed will be replaced. Accepted and dismissed ones stay as they are.')).toBeInTheDocument();
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Cancel' })).toHaveFocus());
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('uses the singular for one', async () => {
    const { dialog } = await openFrom(aSuggestionRun({ pending: [aSuggestion()] }));

    expect(within(dialog).getByText('1 suggestion not yet reviewed will be replaced. Accepted and dismissed ones stay as they are.')).toBeInTheDocument();
  });

  it('sends nothing when cancelled, with Escape too, and returns focus to Suggest from posting', async () => {
    const { user, organization, opener, dialog } = await openFrom(aSuggestionRun());

    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(opener).toHaveFocus());

    await user.click(opener);
    await screen.findByRole('dialog');
    await user.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(opener).toHaveFocus());

    expect(organization.requests).toEqual([]);
    expect(texts()).toEqual(['5+ years backend', 'PostgreSQL', 'English B2+']);
  });

  it('asks again on Suggest again: the new answer becomes the list', async () => {
    const next = aSuggestionRun({ id: 'r-2', pending: [aSuggestion({ id: 's-7', text: 'Kotlin' })] });
    const { user, organization, opener, dialog } = await openFrom(aSuggestionRun(), [next]);

    await user.click(within(dialog).getByRole('button', { name: 'Suggest again' }));

    await waitFor(() => expect(texts()).toEqual(['Kotlin']));
    expect(organization.requests).toEqual([{ method: 'POST', path: URL, body: {} }]);
    await waitFor(() => expect(opener).toHaveFocus());
  });

  it('reads in Turkish', async () => {
    const shown = show(aSuggestionRun());
    await shown.i18n.changeLanguage('tr');
    await waitFor(() => expect(texts()).toHaveLength(3));
    await shown.user.click(screen.getByRole('button', { name: 'İlandan öner' }));

    const dialog = await screen.findByRole('dialog');
    expect(dialog).toHaveAccessibleName('Yeniden önerilsin mi?');
    expect(within(dialog).getByText('Henüz incelenmemiş 3 öneri yenileriyle değiştirilecek. Kabul edilenler ve reddedilenler olduğu gibi kalır.')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Yeniden öner' })).toBeInTheDocument();
  });
});
