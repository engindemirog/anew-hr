import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import type { CurrentUser } from '../auth/useAuth';
import { anApplication, aPosition, hilal, meReturns, mert, pipelineOrganization, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { IMPORT_MAX_BYTES, importUrl } from './importApi';
import type { ApplicationDetails } from './pipelineApi';
import { POSITIONS_URL, type PositionStatus } from './positionBadges';

const IMPORT_URL = importUrl('p-1');
const PIPELINE_URL = `${POSITIONS_URL}/p-1/pipeline`;
const CSV = 'full_name,email,phone,source,consent_status,consent_date,retention_end\r\nZeynep Örnek,zeynep@example.test,,Email,Given,2026-12-01,2027-12-01\r\n';

const csv = (content = CSV, name = 'applicants.csv') => new File([content], name, { type: 'text/csv' });

interface Sent {
  confirmed: string | undefined;
  file: string;
}

/** The import endpoint as the tests drive it: every request's form is kept (read as text: test/formDataFetch.ts). */
function importEndpoint(answer: () => Response | Promise<Response> = () => HttpResponse.json({ created: 3 }, { status: 201 })) {
  const sent: Sent[] = [];
  const handler = http.post(IMPORT_URL, async ({ request }) => {
    const body = await request.text();
    const confirmed = /name="confirmed"\r\n\r\n([^\r]*)\r\n/.exec(body)?.[1];
    const start = body.indexOf('\r\n\r\n', body.indexOf('name="file"')) + 4;
    sent.push({ confirmed, file: body.slice(start, body.indexOf('\r\n--', start)) });
    return answer();
  });
  return { sent, handler };
}

function show({
  user = sena as CurrentUser,
  applications = [anApplication({ id: 'app-1', candidateBusinessId: 'A-0001' })] as ApplicationDetails[],
  status = 'Open' as PositionStatus,
  endpoint = importEndpoint(),
} = {}) {
  const organization = pipelineOrganization({ positions: [aPosition({ status })], applications });
  let boardLoads = 0;
  server.events.on('request:start', ({ request }) => {
    if (request.method === 'GET' && new URL(request.url).pathname === PIPELINE_URL) boardLoads += 1;
  });
  server.use(endpoint.handler, sessionContinues(), meReturns(user), ...organization.handlers);
  return { ...renderApp(undefined, { route: '/positions/p-1/pipeline' }), sent: endpoint.sent, loads: () => boardLoads, person: userEvent.setup() };
}

async function open(options: Parameters<typeof show>[0] = {}) {
  const shown = show(options);
  const opener = await screen.findByRole('button', { name: 'Import CSV' });
  await shown.person.click(opener);
  const dialog = await screen.findByRole('dialog');
  return { ...shown, opener, dialog, fileField: within(dialog).getByLabelText('CSV file') as HTMLInputElement, confirm: within(dialog).getByRole('checkbox') };
}

async function ready(shown: Awaited<ReturnType<typeof open>>, file = csv()) {
  await shown.person.upload(shown.fileField, file);
  await shown.person.click(shown.confirm);
}

describe('Import CSV on the Pipeline (spec 0022, AC-8, AC-9)', () => {
  it.each([sena, mert])('offers $role Import CSV in the toolbar right after Export CSV', async (user) => {
    show({ user });

    const button = await screen.findByRole('button', { name: 'Import CSV' });
    expect(button).toHaveClass('button-secondary', 'pipeline-import');
    expect(button.previousElementSibling).toHaveTextContent('Export CSV');
    expect(button.closest('.pipeline-toolbar')!.lastElementChild).toBe(button);
  });

  it('offers it on an empty board, where Export CSV is absent', async () => {
    show({ applications: [] });

    expect(await screen.findByRole('button', { name: 'Import CSV' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Export CSV' })).not.toBeInTheDocument();
  });

  it.each([
    ['the Hiring Manager', hilal, 'Open'],
    ['a Draft position', sena, 'Draft'],
    ['a Closed position', sena, 'Closed'],
  ] as const)('never offers it to %s', async (_, user, status) => {
    show({ user, status });

    expect(await screen.findByRole('heading', { name: 'Backend Developer — POZ-2026-001', level: 2 })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Import CSV' })).not.toBeInTheDocument();
  });
});

describe('Import candidates from CSV dialog (spec 0022, AC-1, AC-4, AC-5, AC-9)', () => {
  it('opens labelled with the position, lists the columns with their rules, the file, the confirmation and the notice', async () => {
    const { dialog, fileField, confirm } = await open();

    expect(dialog).toHaveAccessibleName('Import candidates from CSV — POZ-2026-001');
    expect(within(dialog).getByText(/Each row creates a new candidate and an application in Screening on this position, masked\./)).toBeInTheDocument();
    const columns = within(dialog).getByRole('list', { name: 'Columns' });
    expect(within(columns).getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'full_name — required, at most 150 characters',
      'email — e-mail address; e-mail or phone required in every row',
      'phone — 7–20 characters: digits, spaces, +, -, ( ) with at least 7 digits',
      'source — Email, Referral, JobBoard or Other',
      'consent_status — Given or NotGiven',
      'consent_date — required when Given, empty when NotGiven; not in the future, at most two years back',
      'retention_end — required, after today, at most two years ahead',
    ]);
    expect(within(dialog).getByText(/at most 1 MB and 500 rows\. People already on file are refused/)).toBeInTheDocument();
    expect(fileField).toHaveAttribute('type', 'file');
    expect(fileField).toHaveFocus();
    expect(confirm).toHaveAccessibleName("I confirm that these people applied to this position and that each row's consent and retention end are as recorded with them.");
    expect(confirm).not.toBeChecked();
    const notice = within(dialog).getByText(/Your import is recorded in the audit log\. CVs are not imported/).closest('p')!;
    expect(notice).toHaveClass('pipeline-notice');
    expect(notice.querySelector('svg')).not.toBeNull();
  });

  it('keeps Import unavailable with its hint until a file is chosen and the confirmation ticked, and sends nothing before', async () => {
    const shown = await open();
    const submit = within(shown.dialog).getByRole('button', { name: 'Import' });

    expect(submit).toHaveAttribute('aria-disabled', 'true');
    expect(submit).toHaveAccessibleDescription('Choose a file and confirm');
    await shown.person.click(submit);
    await shown.person.upload(shown.fileField, csv());
    expect(submit).toHaveAttribute('aria-disabled', 'true');
    await shown.person.click(submit);
    expect(shown.sent).toEqual([]);

    await shown.person.click(shown.confirm);
    expect(submit).not.toHaveAttribute('aria-disabled');
    expect(submit).not.toHaveAccessibleDescription();
    expect(within(shown.dialog).queryByText('Choose a file and confirm')).not.toBeInTheDocument();
  });

  it('refuses a file over 1 MB in the browser, announces it focused, clears the field and sends nothing', async () => {
    const shown = await open();

    // A browser fires change once its file picker has closed and given focus back; user-event's upload gives focus back after
    // the change, so the choice is made here as the browser makes it.
    fireEvent.change(shown.fileField, { target: { files: [csv('x'.repeat(IMPORT_MAX_BYTES + 1), 'big.csv')] } });

    const alert = await within(shown.dialog).findByRole('alert');
    expect(alert).toHaveTextContent('The file is larger than 1 MB.');
    await waitFor(() => expect(alert).toHaveFocus());
    await shown.person.click(shown.confirm);
    expect(shown.fileField.value).toBe('');
    expect(within(shown.dialog).getByRole('button', { name: 'Import' })).toHaveAttribute('aria-disabled', 'true');
    expect(shown.sent).toEqual([]);
  });

  it('imports the file with the confirmation, closes, reloads the board, says how many and returns focus to Import CSV', async () => {
    const shown = await open();
    const loadsBefore = shown.loads();
    await ready(shown);

    await shown.person.click(within(shown.dialog).getByRole('button', { name: 'Import' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(shown.sent).toEqual([{ confirmed: 'true', file: CSV }]);
    expect(screen.getByText('Imported 3 candidates into Screening.').closest('[role=status]')).not.toBeNull();
    await waitFor(() => expect(shown.loads()).toBe(loadsBefore + 1));
    await waitFor(() => expect(shown.opener).toHaveFocus());
    server.events.removeAllListeners();
  });

  it('says the singular line for one candidate', async () => {
    const shown = await open({ endpoint: importEndpoint(() => HttpResponse.json({ created: 1 }, { status: 201 })) });
    await ready(shown);
    await shown.person.click(within(shown.dialog).getByRole('button', { name: 'Import' }));

    expect(await screen.findByText('Imported 1 candidate into Screening.')).toBeInTheDocument();
    server.events.removeAllListeners();
  });

  it('while importing shows Importing…, disables Cancel, the file and the confirmation, and ignores a second press', async () => {
    const shown = await open({
      endpoint: importEndpoint(async () => {
        await delay(150);
        return HttpResponse.json({ created: 1 }, { status: 201 });
      }),
    });
    await ready(shown);

    await shown.person.click(within(shown.dialog).getByRole('button', { name: 'Import' }));
    const busy = await within(shown.dialog).findByRole('button', { name: 'Importing…' });
    expect(busy).toHaveAttribute('aria-disabled', 'true');
    expect(busy).toHaveAttribute('aria-busy', 'true');
    expect(within(shown.dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled();
    expect(shown.fileField).toBeDisabled();
    expect(shown.confirm).toBeDisabled();
    await shown.person.click(busy);

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(shown.sent).toHaveLength(1);
    server.events.removeAllListeners();
  });

  it('lists refused rows by row, column and reason with the count of the rest, focused; clears the file and keeps the confirmation', async () => {
    const refused = [
      { row: 2, column: null, code: 'FieldCount' },
      { row: 3, column: 'full_name', code: 'Formula' },
      { row: 4, column: 'email', code: 'OnFile' },
      { row: 5, column: 'retention_end', code: 'RetentionTooLate' },
    ];
    const shown = await open({ endpoint: importEndpoint(() => HttpResponse.json({ status: 409, code: 'import.rows-refused', refused, more: 140 }, { status: 409 })) });
    await ready(shown);

    await shown.person.click(within(shown.dialog).getByRole('button', { name: 'Import' }));

    const alert = await within(shown.dialog).findByRole('alert');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(alert).getByText('Nothing was created. Fix these rows and choose the file again:')).toBeInTheDocument();
    expect(within(alert).getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'Row 2: the row has more or fewer fields than the heading row',
      'Row 3 — full_name: starts with a formula character',
      'Row 4 — email: already on file: add them from their candidate record',
      'Row 5 — retention_end: more than two years ahead',
    ]);
    expect(within(alert).getByText('… and 140 more problems')).toBeInTheDocument();
    expect(shown.fileField.files).toHaveLength(0);
    expect(shown.confirm).toBeChecked();
    expect(within(shown.dialog).getByRole('button', { name: 'Import' })).toHaveAttribute('aria-disabled', 'true');
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    server.events.removeAllListeners();
  });

  it('shows no "and more" line when every refused row is listed', async () => {
    const shown = await open({
      endpoint: importEndpoint(() => HttpResponse.json({ code: 'import.rows-refused', refused: [{ row: 7, column: 'phone', code: 'Phone' }], more: 0 }, { status: 409 })),
    });
    await ready(shown);
    await shown.person.click(within(shown.dialog).getByRole('button', { name: 'Import' }));

    const alert = await within(shown.dialog).findByRole('alert');
    expect(within(alert).getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Row 7 — phone: not a valid phone number']);
    expect(alert).not.toHaveTextContent('more');
    server.events.removeAllListeners();
  });

  it.each([
    [400, { code: 'import.not-utf8' }, 'Save the file as CSV UTF-8.'],
    [400, { code: 'import.separator' }, 'The heading row must be separated by commas or by semicolons: exactly one of the two.'],
    [400, { code: 'import.headings' }, 'The heading row must hold exactly the seven column keys listed above, each once.'],
    [400, { code: 'import.damaged', row: 3 }, "The file's quoting is damaged at row 3."],
    [400, { code: 'import.field-too-long', row: 12 }, 'A field at row 12 is longer than 1,000 characters.'],
    [400, { code: 'import.no-rows' }, 'The file holds no candidate rows.'],
    [400, { code: 'import.too-many-rows' }, 'The file has more than 500 rows.'],
    [400, { code: 'import.empty' }, 'The file is empty.'],
    [400, { code: 'import.form-unreadable' }, 'The upload could not be read. Choose the file again.'],
    [400, { code: 'import.too-large' }, 'The file is larger than 1 MB.'],
    [409, { code: 'import.too-many-applications', placesLeft: 2 }, 'This position can take 2 more applications: it holds at most 500.'],
    [409, { code: 'import.too-many-applications', placesLeft: 1 }, 'This position can take 1 more application: it holds at most 500.'],
    [409, { code: 'applications.position-not-open' }, 'This position is not open: candidates can only be imported into an open position.'],
    [404, { code: 'not-found' }, 'This position does not exist.'],
    [403, { code: 'auth.forbidden' }, 'You do not have permission to import candidates.'],
    [500, { code: 'internal' }, 'The import could not be completed. Nothing was created.'],
  ])('on %i %o announces one message, focused, and keeps the dialog open', async (status, body, text) => {
    const shown = await open({ endpoint: importEndpoint(() => HttpResponse.json({ status, ...body }, { status })) });
    await ready(shown);

    await shown.person.click(within(shown.dialog).getByRole('button', { name: 'Import' }));

    const alert = await within(shown.dialog).findByRole('alert');
    expect(alert).toHaveTextContent(text);
    await waitFor(() => expect(alert).toHaveFocus());
    expect(within(alert).queryByRole('list')).not.toBeInTheDocument();
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    server.events.removeAllListeners();
  });

  it('can import again after a server error, with the same file still chosen', async () => {
    let fail = true;
    const shown = await open({ endpoint: importEndpoint(() => (fail ? problem(500, 'internal') : HttpResponse.json({ created: 2 }, { status: 201 }))) });
    await ready(shown);
    await shown.person.click(within(shown.dialog).getByRole('button', { name: 'Import' }));
    await within(shown.dialog).findByRole('alert');

    fail = false;
    await shown.person.click(within(shown.dialog).getByRole('button', { name: 'Import' }));

    expect(await screen.findByText('Imported 2 candidates into Screening.')).toBeInTheDocument();
    expect(shown.sent).toHaveLength(2);
    server.events.removeAllListeners();
  });

  it.each(['{Escape}', 'Cancel'])('closes with %s, imports nothing and returns focus to Import CSV', async (how) => {
    const shown = await open();

    if (how === 'Cancel') await shown.person.click(within(shown.dialog).getByRole('button', { name: 'Cancel' }));
    else await shown.person.keyboard(how);

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(shown.opener).toHaveFocus());
    expect(shown.sent).toEqual([]);
    server.events.removeAllListeners();
  });

  it('works from the keyboard: the confirmation with Space, Import with Enter', async () => {
    const shown = show();
    const opener = await screen.findByRole('button', { name: 'Import CSV' });
    opener.focus();
    await shown.person.keyboard('{Enter}');
    const dialog = await screen.findByRole('dialog');
    await shown.person.upload(within(dialog).getByLabelText('CSV file'), csv());

    within(dialog).getByRole('checkbox').focus();
    await shown.person.keyboard(' ');
    await shown.person.tab();
    await shown.person.tab();
    expect(within(dialog).getByRole('button', { name: 'Import' })).toHaveFocus();
    await shown.person.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(shown.sent).toHaveLength(1);
    server.events.removeAllListeners();
  });

  it('works in Turkish', async () => {
    const shown = show({ endpoint: importEndpoint(() => HttpResponse.json({ code: 'import.rows-refused', refused: [{ row: 3, column: 'email', code: 'OnFile' }], more: 4 }, { status: 409 })) });
    await shown.i18n.changeLanguage('tr');
    await shown.person.click(await screen.findByRole('button', { name: "CSV'den içe aktar" }));
    const dialog = await screen.findByRole('dialog');

    expect(dialog).toHaveAccessibleName("CSV'den aday içe aktar — POZ-2026-001");
    expect(within(dialog).getByText(/Her satır bu pozisyonda yeni bir aday ve Ön değerlendirme aşamasında maskeli bir başvuru oluşturur\./)).toBeInTheDocument();
    expect(within(dialog).getByRole('list', { name: 'Sütunlar' })).toBeInTheDocument();
    expect(within(dialog).getByText(/İçe aktarımınız denetim loguna kaydedilir\./)).toBeInTheDocument();
    expect(within(dialog).getByText('Bir dosya seçin ve onaylayın')).toBeInTheDocument();
    await shown.person.upload(within(dialog).getByLabelText('CSV dosyası'), csv());
    await shown.person.click(within(dialog).getByRole('checkbox', { name: /Bu kişilerin bu pozisyona başvurduğunu/ }));
    await shown.person.click(within(dialog).getByRole('button', { name: 'İçe aktar' }));

    const alert = await within(dialog).findByRole('alert');
    expect(within(alert).getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Satır 3 — email: zaten kayıtlı: aday kaydından ekleyin']);
    expect(within(alert).getByText('… ve 4 sorun daha')).toBeInTheDocument();
    expect(rawKeysIn(document.body)).toEqual([]);
    expect(shown.missingKeys).toEqual([]);
    server.events.removeAllListeners();
  });

  it('says the Turkish success line', async () => {
    const shown = show();
    await shown.i18n.changeLanguage('tr');
    await shown.person.click(await screen.findByRole('button', { name: "CSV'den içe aktar" }));
    const dialog = await screen.findByRole('dialog');
    await shown.person.upload(within(dialog).getByLabelText('CSV dosyası'), csv());
    await shown.person.click(within(dialog).getByRole('checkbox'));
    await shown.person.click(within(dialog).getByRole('button', { name: 'İçe aktar' }));

    expect(await screen.findByText('3 aday Ön değerlendirme aşamasına aktarıldı.')).toBeInTheDocument();
    expect(rawKeysIn(document.body)).toEqual([]);
    server.events.removeAllListeners();
  });
});
