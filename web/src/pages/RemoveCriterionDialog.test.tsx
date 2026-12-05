import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http } from 'msw';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { aCriterion, aPosition, meReturns, positionOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { isInsideInert, refuseFocusInsideInert } from '../test/inert';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import type { Criterion } from './criterionBadges';
import { POSITIONS_URL } from './positionBadges';

const THREE: Criterion[] = [
  aCriterion({ id: 'c-1', text: 'A first criterion' }),
  aCriterion({ id: 'c-2', text: 'A second criterion' }),
  aCriterion({ id: 'c-3', text: 'A third criterion' }),
];

async function openDialog(text: string, { criteria = THREE, before = [] as Parameters<typeof server.use> } = {}) {
  const organization = positionOrganization({ positions: [aPosition({ criteria, version: 9 })] });
  server.use(sessionContinues(), meReturns(sena), ...before, ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/positions/p-1' });
  const user = userEvent.setup();
  const opener = await screen.findByRole('button', { name: `Remove “${text}”` });
  await user.click(opener);
  return { ...rendered, organization, user, opener, dialog: await screen.findByRole('dialog') };
}

const rows = () => Array.from(document.querySelectorAll<HTMLElement>('.criteria-list > li'));
const texts = () => rows().map((row) => row.querySelector('.criterion-text')?.textContent);

/** Focus rests on this element in a browser too: it is focused, and nothing around it is inert any more. */
async function focusRestsOn(element: () => HTMLElement) {
  await waitFor(() => expect(element()).toHaveFocus());
  expect(isInsideInert(element())).toBe(false);
  expect(document.querySelector('[inert]')).toBeNull();
}

describe('Remove criterion dialog (spec 0009, AC-3, AC-9)', () => {
  // A browser drops focus moved inside the page while the dialog keeps it inert; jsdom would not (VERIFY round 1, M-1).
  let restoreFocus: () => void;
  beforeEach(() => {
    restoreFocus = refuseFocusInsideInert();
  });
  afterEach(() => restoreFocus());

  it('names the criterion, removes it on confirm, closes the gap, announces it and puts focus on the next row', async () => {
    const { organization, user, dialog, container } = await openDialog('A second criterion');

    expect(dialog).toHaveAccessibleName('Remove criterion?');
    expect(dialog).toHaveTextContent('“A second criterion” leaves this position’s criteria. It cannot be restored: adding it again creates a new criterion.');
    const confirm = within(dialog).getByRole('button', { name: 'Remove' });
    await waitFor(() => expect(confirm).toHaveFocus());
    await user.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(organization.requests).toEqual([{ method: 'POST', path: `${POSITIONS_URL}/p-1/criteria/c-2/remove`, body: { version: 9 } }]);
    expect(texts()).toEqual(['A first criterion', 'A third criterion']);
    await focusRestsOn(() => rows()[1]);
    expect(document.querySelector('.criteria-status')).toHaveTextContent('“A second criterion” removed.');
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('puts focus on the new last row after removing the last one', async () => {
    const { user, dialog } = await openDialog('A third criterion');

    await user.click(within(dialog).getByRole('button', { name: 'Remove' }));

    await waitFor(() => expect(texts()).toEqual(['A first criterion', 'A second criterion']));
    await focusRestsOn(() => rows()[1]);
  });

  it('puts focus on Add criterion when none is left', async () => {
    const { user, dialog } = await openDialog('A first criterion', { criteria: [THREE[0]] });

    await user.click(within(dialog).getByRole('button', { name: 'Remove' }));

    expect(await screen.findByText('No criteria yet')).toBeInTheDocument();
    await focusRestsOn(() => screen.getByRole('button', { name: 'Add criterion' }));
  });

  it('shows the criterion’s markup as written in the question', async () => {
    const { dialog } = await openDialog('<b>bold</b>', { criteria: [aCriterion({ text: '<b>bold</b>' })] });

    expect(dialog).toHaveTextContent('“<b>bold</b>” leaves');
    expect(dialog.querySelector('b')).toBeNull();
  });

  it('waits while removing: the button says so and Escape does not close', async () => {
    const before = [
      http.post(`${POSITIONS_URL}/p-1/criteria/c-1/remove`, async () => {
        await delay('infinite');
        return problem(500, 'never');
      }),
    ];
    const { user, dialog } = await openDialog('A first criterion', { before });

    await user.click(within(dialog).getByRole('button', { name: 'Remove' }));

    const removing = await within(dialog).findByRole('button', { name: 'Removing…' });
    expect(removing).toBeDisabled();
    expect(removing).toHaveAttribute('aria-busy', 'true');
    await user.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it.each([
    ['positions.changed', 409, 'Someone else changed this position meanwhile. Nothing was removed. Reload to see the current criteria.', true],
    ['positions.not-draft', 409, 'This position is no longer a draft, so its criteria are fixed. Nothing was removed.', true],
    ['not-found', 404, 'This criterion was already removed. Reload to see the current criteria.', true],
    ['server-error', 500, 'The criterion could not be removed. Please try again.', false],
  ])('explains a removal refused as %s', async (code, status, message, reload) => {
    const before = [http.post(`${POSITIONS_URL}/p-1/criteria/c-1/remove`, () => problem(status, code))];
    const { user, dialog } = await openDialog('A first criterion', { before });

    await user.click(within(dialog).getByRole('button', { name: 'Remove' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(message);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(dialog).queryByRole('button', { name: 'Reload' }) !== null).toBe(reload);
    expect(within(dialog).queryByRole('button', { name: 'Remove' }) !== null).toBe(!reload);
    expect(texts()).toEqual(['A first criterion', 'A second criterion', 'A third criterion']);
  });

  it('closes with Escape and returns focus to the Remove button that opened it', async () => {
    const { user, opener } = await openDialog('A second criterion');

    await user.keyboard('{Escape}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(opener).toHaveFocus());
  });

  it('shows the dialog in Turkish', async () => {
    const organization = positionOrganization({ positions: [aPosition({ criteria: THREE })] });
    server.use(sessionContinues(), meReturns(sena), ...organization.handlers);
    const { i18n, missingKeys } = renderApp(undefined, { route: '/positions/p-1' });
    const user = userEvent.setup();
    await screen.findByRole('button', { name: 'Remove “A first criterion”' });
    await i18n.changeLanguage('tr');

    await user.click(await screen.findByRole('button', { name: '“A first criterion” kriterini kaldır' }));

    const dialog = await screen.findByRole('dialog', { name: 'Kriter kaldırılsın mı?' });
    expect(dialog).toHaveTextContent('“A first criterion” bu pozisyonun kriterlerinden çıkar.');
    expect(within(dialog).getByRole('button', { name: 'Kaldır' })).toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });
});
