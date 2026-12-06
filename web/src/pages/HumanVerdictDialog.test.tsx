import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { anApplication, assessedView, matchOrganization, meReturns, mert, pipelineOrganization, problem, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';

const VERDICT_URL = '/api/v1/match-assessments/ma-1/criteria/c-2/human-verdicts';

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

function show(before: Parameters<typeof server.use> = []) {
  const match = matchOrganization({ view: assessedView() });
  const organization = pipelineOrganization({ applications: [anApplication()] });
  server.use(sessionContinues(), meReturns(mert), ...before, ...match.handlers, ...organization.handlers);
  const rendered = renderApp(undefined, { route: '/applications/app-1' });
  return { ...rendered, match, user: userEvent.setup() };
}

const rows = () => Array.from(document.querySelectorAll<HTMLElement>('.match-row'));

async function open(user: ReturnType<typeof userEvent.setup>) {
  await waitFor(() => expect(rows()).toHaveLength(3));
  const button = within(rows()[1]).getByRole('button', { name: 'Record human verdict: Kubernetes in production' });
  await user.click(button);
  return { button, dialog: await screen.findByRole('dialog', { name: 'Record human verdict' }) };
}

describe('Record human verdict (spec 0016, AC-6, AC-10)', () => {
  it('shows the criterion and the engine’s verdict read only, the verdict as a radio group, and the note with its counter', async () => {
    const { user, container } = show();
    const { dialog } = await open(user);

    expect(within(dialog).getByText('Kubernetes in production')).toHaveClass('human-verdict-criterion');
    expect(dialog.querySelector('.verdict-pill')).toHaveTextContent('Uncertain');
    const group = within(dialog).getByRole('group', { name: 'Your verdict' });
    expect(within(group).getAllByRole('radio').map((r) => r.closest('label')?.textContent)).toEqual(['Met', 'Not met', 'Uncertain']);
    expect(within(group).getAllByRole('radio')[0]).toHaveFocus();
    const note = within(dialog).getByRole('textbox', { name: 'Note' });
    await user.type(note, 'Çok iyi 👍');
    expect(within(dialog).getByText('9 / 1000 characters')).toHaveAttribute('aria-live', 'polite');
    expect(note).toHaveAccessibleDescription(expect.stringContaining('Do not include personal details that identify the candidate.'));
    expect(rawKeysIn(container)).toEqual([]);
  });

  it('records the verdict, closes, returns focus to the row’s button and shows it on the row', async () => {
    const { user, match } = show();
    const { button, dialog } = await open(user);

    await user.click(within(dialog).getByRole('radio', { name: 'Met' }));
    await user.type(within(dialog).getByRole('textbox', { name: 'Note' }), '  Runs our cluster, shown in the interview.  ');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(match.requests.at(-1)).toEqual({ method: 'POST', url: VERDICT_URL, body: { verdict: 'Met', note: '  Runs our cluster, shown in the interview.  ' } });
    expect(rows()[1].querySelector('.match-human')).toHaveTextContent('Human verdict: Met — Runs our cluster, shown in the interview. · Mert Manager');
    expect(rows()[1].querySelectorAll('.verdict-pill')[0]).toHaveTextContent('Uncertain');
    expect(document.querySelector('.match-counts')).toHaveTextContent('1 by a person');
    await waitFor(() => expect(within(rows()[1]).getByRole('button', { name: /Record human verdict/ })).toHaveFocus());
    expect(button.isConnected).toBe(true);
  });

  it.each([
    ['no verdict', null, 'Checked in the interview.', 'Choose a verdict.', 'radio'],
    ['a note too short', 'Met', 'Too short', 'Write between 10 and 1000 characters.', 'textbox'],
    ['a note too long', 'NotMet', 'x'.repeat(1001), 'Write between 10 and 1000 characters.', 'textbox'],
  ] as const)('keeps the dialog open on %s, with the error on its field and focus there', async (_, verdict, note, error, focus) => {
    const { user } = show();
    const { dialog } = await open(user);

    if (verdict) await user.click(within(dialog).getByRole('radio', { name: verdict === 'Met' ? 'Met' : 'Not met' }));
    const field = within(dialog).getByRole('textbox', { name: 'Note' });
    await user.click(field);
    await user.paste(note);
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    expect(await within(dialog).findByText(error)).toHaveClass('field-error');
    if (focus === 'radio') expect(within(dialog).getAllByRole('radio')[0]).toHaveFocus();
    else expect(field).toHaveFocus();
    expect(rows()[1].querySelector('.match-human')).toBeNull();
  });

  it('says Saving… while it saves and ignores a second press', async () => {
    let calls = 0;
    // The answer waits until the second press was made, so the press always meets a request still running.
    let release = () => {};
    const answered = new Promise<void>((resolve) => (release = resolve));
    const { user } = show([
      http.post(VERDICT_URL, async () => {
        calls++;
        await answered;
        return problem(500, 'server');
      }),
    ]);
    const { dialog } = await open(user);
    await user.click(within(dialog).getByRole('radio', { name: 'Met' }));
    await user.type(within(dialog).getByRole('textbox', { name: 'Note' }), 'Checked in the interview.');

    await user.click(within(dialog).getByRole('button', { name: 'Save' }));
    const saving = await within(dialog).findByRole('button', { name: 'Saving…' });
    expect(saving).toHaveAttribute('aria-busy', 'true');
    await user.click(saving);
    release();

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The verdict could not be recorded. Try again.');
    expect(calls).toBe(1);
    expect(within(dialog).getByRole('button', { name: 'Save' })).toBeInTheDocument();
  });

  it('offers Reload when the assessment changed meanwhile, which closes the dialog and loads the card again', async () => {
    const { user, match } = show([http.post(VERDICT_URL, () => problem(409, 'match.changed'))]);
    const { dialog } = await open(user);
    await user.click(within(dialog).getByRole('radio', { name: 'Not met' }));
    await user.type(within(dialog).getByRole('textbox', { name: 'Note' }), 'Checked in the interview.');
    await user.click(within(dialog).getByRole('button', { name: 'Save' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent('This assessment is no longer the newest one, or its evidence was deleted. Nothing was recorded. Reload to see the current assessment.');
    expect(alert).toHaveFocus();
    expect(within(dialog).queryByRole('textbox')).toBeNull();
    const gets = match.requests.filter((r) => r.method === 'GET').length;
    await user.click(within(dialog).getByRole('button', { name: 'Reload' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    await waitFor(() => expect(match.requests.filter((r) => r.method === 'GET').length).toBe(gets + 1));
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Criteria match' })).toHaveFocus());
  });

  it('closes with Escape, sending nothing, and returns focus to the row’s button', async () => {
    const { user, match } = show();
    const { button } = await open(user);

    await user.keyboard('{Escape}');

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(button).toHaveFocus();
    expect(match.requests.filter((r) => r.method === 'POST')).toEqual([]);
  });

  it('shows everything in Turkish', async () => {
    const { user, i18n, container } = show();
    await i18n.changeLanguage('tr');
    await waitFor(() => expect(rows()).toHaveLength(3));
    await user.click(within(rows()[1]).getByRole('button', { name: 'İnsan kararı kaydet: Kubernetes in production' }));

    const dialog = await screen.findByRole('dialog', { name: 'İnsan kararı kaydet' });
    expect(within(dialog).getByRole('group', { name: 'Sizin kararınız' })).toBeInTheDocument();
    expect(within(dialog).getAllByRole('radio').map((r) => r.closest('label')?.textContent)).toEqual(['Karşılıyor', 'Karşılamıyor', 'Belirsiz']);
    expect(within(dialog).getByRole('textbox', { name: 'Not' })).toBeInTheDocument();
    expect(within(dialog).getByRole('textbox', { name: 'Not' })).toHaveAccessibleDescription(expect.stringContaining('Adayı tanıtan kişisel bilgiler yazmayın.'));
    await user.click(within(dialog).getByRole('button', { name: 'Kaydet' }));
    expect(await within(dialog).findByText('Bir karar seçin.')).toBeInTheDocument();
    expect(within(dialog).getByText('10 ile 1000 karakter arasında yazın.')).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
    expect(rawKeysIn(dialog)).toEqual([]);
  });
});
