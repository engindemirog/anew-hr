import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { aKit, aKitSuggestion, anApplication, assessedView, kitOrganization, matchOrganization, meReturns, pipelineOrganization, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { KitSuggestion } from './kitApi';
import { APPLICATIONS_URL } from './pipelineApi';

const RUNS_URL = `${APPLICATIONS_URL}/app-1/interview-question-runs`;

async function openWith(suggestions: KitSuggestion[]) {
  const organization = kitOrganization({ view: aKit({ suggestions }) });
  const match = matchOrganization({ view: assessedView() });
  const pipeline = pipelineOrganization({ applications: [anApplication()] });
  server.use(sessionContinues(), meReturns(sena), ...organization.handlers, ...match.handlers, ...pipeline.handlers);
  const rendered = renderApp(undefined, { route: '/applications/app-1' });
  const user = userEvent.setup();
  await screen.findByText(suggestions[0].question);
  const opener = screen.getByRole('button', { name: 'Suggest interview questions (1 uncertain)' });
  await user.click(opener);
  return { ...rendered, user, opener, kit: organization, dialog: await screen.findByRole('dialog') };
}

const TWO = [aKitSuggestion(), aKitSuggestion({ id: 's-2', question: 'Which tools did you use to watch the cluster?' })];

describe('Replace kit suggestions dialog (spec 0018, AC-5, AC-10)', () => {
  it('names how many undecided suggestions will be replaced and that the kit stays, with focus on Cancel', async () => {
    const { dialog, container } = await openWith(TWO);

    expect(dialog).toHaveAccessibleName('Replace the suggestions?');
    // The spec's sentence exactly, and nothing more (VERIFY r1 F-3).
    expect(dialog.querySelector('.replace-suggestions-body')!.textContent).toBe('2 suggestions not yet reviewed will be replaced. The interview kit stays as it is.');
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Cancel' })).toHaveFocus());
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('uses the singular for one', async () => {
    const { dialog } = await openWith([aKitSuggestion()]);

    expect(dialog.querySelector('.replace-suggestions-body')!.textContent).toBe('1 suggestion not yet reviewed will be replaced. The interview kit stays as it is.');
  });

  it('sends nothing when cancelled, giving focus back to the button', async () => {
    const { user, dialog, opener, kit } = await openWith(TWO);

    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(document.activeElement).toBe(opener);
    expect(kit.requests.filter((r) => r.url === RUNS_URL)).toEqual([]);
  });

  it('asks again once confirmed, the new suggestions replacing the undecided ones', async () => {
    const { user, dialog, kit } = await openWith(TWO);

    await user.click(within(dialog).getByRole('button', { name: 'Suggest again' }));
    await waitFor(() => expect(kit.requests.filter((r) => r.url === RUNS_URL)).toHaveLength(1));
    await waitFor(() => expect(screen.queryByText('Which tools did you use to watch the cluster?')).toBeNull());
    expect(screen.getByText(/round/)).toBeInTheDocument();
  });

  it('traps focus inside and works in Turkish', async () => {
    const { user, dialog, i18n } = await openWith(TWO);
    await i18n.changeLanguage('tr');

    expect(dialog).toHaveAccessibleName('Öneriler değiştirilsin mi?');
    await user.tab();
    await user.tab();
    await user.tab();
    expect(dialog.contains(document.activeElement)).toBe(true);
    expect(within(dialog).getByRole('button', { name: 'Yeniden öner' })).toBeInTheDocument();
    expect(dialog.querySelector('.replace-suggestions-body')!.textContent).toBe('Henüz incelenmemiş 2 öneri yenileriyle değiştirilecek. Mülakat kiti olduğu gibi kalır.');
  });
});
