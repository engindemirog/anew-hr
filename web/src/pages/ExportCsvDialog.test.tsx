import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import { anApplication, aPosition, hilal, meReturns, mert, pipelineOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { separatorFor } from './exportApi';
import type { ApplicationDetails } from './pipelineApi';
import { POSITIONS_URL, type PositionStatus } from './positionBadges';

const EXPORT_URL = `${POSITIONS_URL}/p-1/pipeline/export`;

const board: ApplicationDetails[] = [
  anApplication({ id: 'app-1', candidateBusinessId: 'A-0001' }),
  anApplication({ id: 'app-2', candidateBusinessId: 'A-0002', retentionEnded: true }),
  anApplication({ id: 'app-3', candidateBusinessId: 'A-0003', stage: 'Interview', archived: true, archivedAt: '2026-12-04T10:00:00Z', archiveReason: 'Other' }),
];

function show({ user = sena as CurrentUser, applications = board, status = 'Open' as PositionStatus, extra = [] as Parameters<typeof server.use> } = {}) {
  const organization = pipelineOrganization({ positions: [aPosition({ status })], applications });
  server.use(...extra, sessionContinues(), meReturns(user), ...organization.handlers);
  return { ...renderApp(undefined, { route: '/positions/p-1/pipeline' }), organization, person: userEvent.setup() };
}

async function open(options: Parameters<typeof show>[0] = {}) {
  const shown = show(options);
  const opener = await screen.findByRole('button', { name: 'Export CSV' });
  await shown.person.click(opener);
  return { ...shown, opener, dialog: await screen.findByRole('dialog') };
}

const exports = (organization: ReturnType<typeof pipelineOrganization>) => organization.requests.filter((r) => r.path === EXPORT_URL);
let click: ReturnType<typeof vi.spyOn>;
let createObjectURL: ReturnType<typeof vi.fn>;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
  createObjectURL = vi.fn(() => 'blob:csv');
  Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() });
  click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
});

afterEach(() => {
  vi.useRealTimers();
  click.mockRestore();
});

describe('Export CSV on the Pipeline (spec 0021, AC-1, AC-6, AC-8)', () => {
  it.each([sena, mert])('offers $role Export CSV in the toolbar after Compare candidates', async (user) => {
    show({ user });

    const button = await screen.findByRole('button', { name: 'Export CSV' });
    expect(button).toHaveClass('button-secondary', 'pipeline-export');
    const toolbar = button.closest('.pipeline-toolbar')!;
    expect(within(toolbar as HTMLElement).getAllByRole('link').at(-1)).toHaveTextContent('Compare candidates');
    // Spec 0022 (plan A-7): Import CSV follows Export CSV on an Open position and is the toolbar's last button then.
    expect(button.nextElementSibling).toBe(within(toolbar as HTMLElement).getByRole('button', { name: 'Import CSV' }));
    expect(toolbar.lastElementChild).toBe(button.nextElementSibling);
  });

  it('offers it with a single application too (no Compare candidates then)', async () => {
    show({ applications: [board[0]] });

    expect(await screen.findByRole('button', { name: 'Export CSV' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Compare candidates' })).not.toBeInTheDocument();
  });

  it('never offers it to the Hiring Manager, on an empty board or on a Draft position', async () => {
    const first = show({ user: hilal });
    expect(await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Export CSV' })).not.toBeInTheDocument();
    first.unmount();

    const second = show({ applications: [] });
    expect(await screen.findByText('No applications yet.', { exact: false })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Export CSV' })).not.toBeInTheDocument();
    second.unmount();

    show({ status: 'Draft' });
    expect(await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Export CSV' })).not.toBeInTheDocument();
  });

  it('opens a labelled dialog that says what the file holds, what it leaves out and that the export is recorded', async () => {
    const { dialog } = await open();

    expect(dialog).toHaveAccessibleName('Export applications as CSV');
    expect(within(dialog).getByText(/business id, stage, status, archive reason and dates\. It holds no name, contact data, CV text, rationale, note or engine result\./)).toBeInTheDocument();
    expect(within(dialog).getByText("Applications whose candidate's retention period has ended are left out.")).toBeInTheDocument();
    const notice = within(dialog).getByText(/Your export is recorded in the audit log\./).closest('p')!;
    expect(notice).toHaveClass('pipeline-notice');
    expect(notice.querySelector('svg')).not.toBeNull();
    const group = within(dialog).getByRole('group', { name: 'Separator' });
    expect(group.tagName).toBe('FIELDSET');
    expect(within(group).getByRole('radio', { name: 'Comma (,)' })).toBeChecked();
    expect(within(group).getByRole('radio', { name: 'Semicolon (;) — for spreadsheet applications set to Turkish' })).not.toBeChecked();
    expect(within(group).getByRole('radio', { name: 'Comma (,)' })).toHaveFocus();
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
  });

  it('exports with the chosen separator, saves the file under the server name, closes and says how many with the left-out line', async () => {
    const { organization, person, dialog, opener } = await open();

    await person.click(within(dialog).getByRole('radio', { name: /Semicolon/ }));
    await person.click(within(dialog).getByRole('button', { name: 'Export' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(exports(organization)).toEqual([{ path: EXPORT_URL, body: { separator: 'Semicolon' } }]);
    expect(click).toHaveBeenCalledTimes(1);
    expect((click.mock.contexts[0] as HTMLAnchorElement).download).toBe('POZ-2026-001_2026-12-05.csv');
    expect(createObjectURL).toHaveBeenCalledTimes(1);
    expect(screen.getByText('Exported 2 applications. 1 application was left out because its retention period ended.').closest('[role=status]')).not.toBeNull();
    await waitFor(() => expect(opener).toHaveFocus());
  });

  it('says only the count when nothing was left out, and Exported 0 applications for a heading-only file', async () => {
    const shown = await open({ applications: [board[0], anApplication({ id: 'app-4', candidateBusinessId: 'A-0004' })] });
    await shown.person.click(within(shown.dialog).getByRole('button', { name: 'Export' }));
    expect(await screen.findByText('Exported 2 applications.')).toBeInTheDocument();
    shown.unmount();

    const none = await open({ applications: [board[1]] });
    await none.person.click(within(none.dialog).getByRole('button', { name: 'Export' }));
    expect(await screen.findByText('Exported 0 applications. 1 application was left out because its retention period ended.')).toBeInTheDocument();
  });

  it('while exporting shows Exporting…, disables Cancel and the separators and ignores a second press', async () => {
    const { organization, person, dialog } = await open({
      extra: [http.post(EXPORT_URL, async () => {
        await delay(150);
        return new HttpResponse('Position\r\n', { headers: { 'Content-Disposition': 'attachment; filename=POZ-2026-001_2026-12-05.csv', 'X-Export-Rows': '0', 'X-Export-Left-Out': '0' } });
      })],
    });
    let calls = 0;
    server.events.on('request:start', ({ request }) => {
      if (request.url.endsWith('/pipeline/export')) calls += 1;
    });

    await person.click(within(dialog).getByRole('button', { name: 'Export' }));
    const busy = await within(dialog).findByRole('button', { name: 'Exporting…' });
    expect(busy).toHaveAttribute('aria-disabled', 'true');
    expect(busy).toHaveAttribute('aria-busy', 'true');
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled();
    within(dialog).getAllByRole('radio').forEach((radio) => expect(radio).toBeDisabled());
    await person.click(busy);

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(calls).toBe(1);
    expect(exports(organization)).toEqual([]);
    server.events.removeAllListeners();
  });

  it.each([
    [500, 'internal', 'The export could not be completed. Nothing was downloaded.'],
    [403, 'auth.forbidden', 'You do not have permission to export these applications.'],
    [404, 'not-found', 'This position was not found.'],
  ])('keeps the dialog open on %i, announces why, downloads nothing and can export again', async (status, code, text) => {
    let fail = true;
    const { person, dialog } = await open({
      extra: [http.post(EXPORT_URL, () => (fail ? problem(status, code) : undefined))],
    });

    await person.click(within(dialog).getByRole('button', { name: 'Export' }));

    const alert = await within(dialog).findByRole('alert');
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(click).not.toHaveBeenCalled();
    fail = false;
    await person.click(within(dialog).getByRole('button', { name: 'Export' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(click).toHaveBeenCalledTimes(1);
  });

  it.each(['{Escape}', 'Cancel'])('closes with %s, exports nothing and returns focus to Export CSV', async (how) => {
    const { organization, person, opener } = await open();

    if (how === 'Cancel') await person.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));
    else await person.keyboard(how);

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(opener).toHaveFocus());
    expect(exports(organization)).toEqual([]);
    expect(click).not.toHaveBeenCalled();
  });

  it('works from the keyboard alone', async () => {
    const { organization, person } = show();
    const opener = await screen.findByRole('button', { name: 'Export CSV' });
    opener.focus();

    await person.keyboard('{Enter}');
    const dialog = await screen.findByRole('dialog');
    await person.keyboard('{ArrowDown}');
    expect(within(dialog).getByRole('radio', { name: /Semicolon/ })).toBeChecked();
    await person.tab();
    await person.tab();
    expect(within(dialog).getByRole('button', { name: 'Export' })).toHaveFocus();
    await person.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(exports(organization)).toEqual([{ path: EXPORT_URL, body: { separator: 'Semicolon' } }]);
  });

  it('works in Turkish, with Semicolon preselected', async () => {
    const shown = show();
    await shown.i18n.changeLanguage('tr');
    await shown.person.click(await screen.findByRole('button', { name: 'CSV olarak dışa aktar' }));
    const dialog = await screen.findByRole('dialog');

    expect(dialog).toHaveAccessibleName('Başvuruları CSV olarak dışa aktar');
    expect(within(dialog).getByText(/Ad, iletişim bilgisi, özgeçmiş metni, gerekçe, not veya motor sonucu içermez\./)).toBeInTheDocument();
    expect(within(dialog).getByText('Saklama süresi dolmuş adayların başvuruları dosyaya alınmaz.')).toBeInTheDocument();
    expect(within(dialog).getByText(/Dışa aktarımınız denetim loguna kaydedilir\./)).toBeInTheDocument();
    const group = within(dialog).getByRole('group', { name: 'Ayırıcı' });
    expect(within(group).getByRole('radio', { name: 'Noktalı virgül (;) — Türkçe ayarlı tablo uygulamaları için' })).toBeChecked();
    expect(within(group).getByRole('radio', { name: 'Virgül (,)' })).not.toBeChecked();
    expect(within(dialog).getByRole('button', { name: 'Vazgeç' })).toBeInTheDocument();
    await shown.person.click(within(dialog).getByRole('button', { name: 'Dışa aktar' }));

    expect(await screen.findByText('2 başvuru dışa aktarıldı. Saklama süresi dolduğu için 1 başvuru dosyaya alınmadı.')).toBeInTheDocument();
    expect(exports(shown.organization)).toEqual([{ path: EXPORT_URL, body: { separator: 'Semicolon' } }]);
    expect(rawKeysIn(document.body)).toEqual([]);
    expect(shown.missingKeys).toEqual([]);
  });

  it.each([
    ['tr', 'Semicolon'],
    ['tr-TR', 'Semicolon'],
    ['en', 'Comma'],
    ['de', 'Comma'],
  ])('preselects for %s the %s separator', (language, separator) => {
    expect(separatorFor(language)).toBe(separator);
  });
});
