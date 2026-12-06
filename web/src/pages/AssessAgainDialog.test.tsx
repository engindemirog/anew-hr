import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { anApplication, assessedView, matchOrganization, meReturns, pipelineOrganization, sena, sessionContinues } from '../test/handlers';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

function show() {
  const match = matchOrganization({ view: assessedView() });
  server.use(sessionContinues(), meReturns(sena), ...match.handlers, ...pipelineOrganization({ applications: [anApplication()] }).handlers);
  return { ...renderApp(undefined, { route: '/applications/app-1' }), match, user: userEvent.setup() };
}

const posts = (match: ReturnType<typeof matchOrganization>) => match.requests.filter((r) => r.method === 'POST');

describe('Assess again (spec 0016, Requirement 5, AC-10)', () => {
  it('asks first: a new paid call, human verdicts stay with the current assessment; Cancel is focused and sends nothing', async () => {
    const { user, match } = show();
    const again = await screen.findByRole('button', { name: 'Assess again' });
    await user.click(again);

    const dialog = await screen.findByRole('dialog', { name: 'Assess again?' });
    expect(dialog).toHaveTextContent('This is a new paid call. Human verdicts on the current assessment stay with it and are not carried over.');
    const cancel = within(dialog).getByRole('button', { name: 'Cancel' });
    expect(cancel).toHaveFocus();
    await user.click(cancel);

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(again).toHaveFocus();
    expect(posts(match)).toEqual([]);
  });

  it('assesses on confirmation and shows the new assessment', async () => {
    const { user, match } = show();
    await user.click(await screen.findByRole('button', { name: 'Assess again' }));
    await user.click(within(await screen.findByRole('dialog', { name: 'Assess again?' })).getByRole('button', { name: 'Assess again' }));

    await waitFor(() => expect(posts(match)).toHaveLength(1));
    await waitFor(() => expect(match.view.assessment?.id).toBe('ma-2'));
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('shows the dialog in Turkish', async () => {
    const { user, i18n } = show();
    await i18n.changeLanguage('tr');
    await user.click(await screen.findByRole('button', { name: 'Yeniden değerlendir' }));

    const dialog = await screen.findByRole('dialog', { name: 'Yeniden değerlendirilsin mi?' });
    expect(dialog).toHaveTextContent('Bu yeni bir ücretli çağrıdır.');
    expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toBeInTheDocument();
  });
});
