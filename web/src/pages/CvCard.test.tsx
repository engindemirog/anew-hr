import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import en from '../i18n/locales/en.json';
import { aCandidate, aCv, candidateOrganization, meReturns, mert, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { CANDIDATES_URL, type CandidateDetails } from './candidateApi';
import { CV_REFUSALS, type CvView } from './cvApi';

const CV_URL = `${CANDIDATES_URL}/cand-1/cv`;

function show({ candidate = aCandidate(), cv, user = sena }: { candidate?: CandidateDetails; cv?: CvView; user?: typeof sena } = {}) {
  const organization = candidateOrganization({ candidates: [candidate], cvs: cv ? { [candidate.id]: cv } : {} });
  server.use(sessionContinues(), meReturns(user), ...organization.handlers);
  return { ...renderApp(undefined, { route: `/candidates/${candidate.id}` }), organization };
}

const cvCard = () => screen.getByRole('region', { name: 'CV' });
const termsOf = (region: HTMLElement) => Array.from(region.querySelectorAll('dt')).map((dt) => [dt.textContent, dt.nextElementSibling?.textContent]);
const fileInput = () => cvCard().querySelector<HTMLInputElement>('input[type="file"]')!;
const pdf = (name = 'cv.pdf') => new File(['%PDF-1.4 synthetic'], name, { type: 'application/pdf' });
const docx = () => new File(['PK synthetic'], 'cv.docx', { type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' });
const status = () => within(cvCard()).getByRole('status');

/** The person picks a file in the browser's dialog: the file input changes and focus stays on the button that opened it. */
const choose = (file: File) => fireEvent.change(fileInput(), { target: { files: [file] } });

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] });
  vi.setSystemTime(new Date('2026-12-05T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe('CV card (spec 0015, AC-1, AC-3, AC-5, AC-6, AC-10)', () => {
  it.each([sena, mert])('shows $role "No CV yet" and uploads a chosen file at once, then shows it and focuses the card', async (user) => {
    show({ user });
    const person = userEvent.setup();

    expect(await within(await screen.findByRole('region', { name: 'CV' })).findByText('No CV yet')).toBeInTheDocument();
    const upload = within(cvCard()).getByRole('button', { name: 'Upload CV' });
    expect(upload).toHaveAccessibleDescription('PDF or DOCX, up to 5 MB and 20 pages');
    expect(fileInput()).toHaveAttribute('accept', expect.stringContaining('.pdf,.docx'));
    await person.click(upload);
    choose(pdf());

    await waitFor(() => expect(termsOf(cvCard())).toEqual([
      ['Format', 'PDF'],
      ['Size', '1 kB'],
      ['Pages', '2'],
      ['Uploaded', 'Dec 5, 2026 by Sena Specialist'],
      ['Text', 'Text read'],
    ]));
    expect(within(cvCard()).getByText('Text read')).toHaveClass('status-badge', 'cv-text-TextRead');
    expect(status()).toHaveTextContent('CV uploaded.');
    await waitFor(() => expect(screen.getByRole('heading', { name: 'CV', level: 3 })).toHaveFocus());
    expect(within(cvCard()).getByRole('button', { name: 'Download original' })).toBeInTheDocument();
    expect(within(cvCard()).getByRole('button', { name: 'Replace CV' })).toHaveAccessibleDescription('PDF or DOCX, up to 5 MB and 20 pages');
    expect(within(cvCard()).getByRole('button', { name: 'Remove' })).toBeInTheDocument();
  });

  it('sits between the KVKK card and the Applications card', async () => {
    show();

    await screen.findByRole('region', { name: 'CV' });
    const regions = screen.getAllByRole('region').map((region) => region.getAttribute('aria-labelledby') && document.getElementById(region.getAttribute('aria-labelledby')!)?.textContent);
    expect(regions.indexOf('KVKK')).toBeLessThan(regions.indexOf('CV'));
    expect(regions.indexOf('CV')).toBeLessThan(regions.findIndex((name) => name?.startsWith('Applications')));
  });

  it('says "Uploading and reading…" while the file is read, keeps the busy button focused and ignores a second choice', async () => {
    let calls = 0;
    show();
    server.use(
      http.post(CV_URL, async () => {
        calls += 1;
        await delay(150);
        return problem(400, 'cvs.too-many-pages');
      }),
    );
    const person = userEvent.setup();

    const upload = await within(await screen.findByRole('region', { name: 'CV' })).findByRole('button', { name: 'Upload CV' });
    upload.focus();
    choose(pdf());

    expect(await within(status()).findByText('Uploading and reading…')).toBeInTheDocument();
    const busy = within(cvCard()).getByRole('button', { name: 'Uploading…' });
    expect(busy).toHaveAttribute('aria-disabled', 'true');
    expect(busy).toHaveFocus();
    await person.click(busy);
    expect(await within(status()).findByText(en.errors.cvs['too-many-pages'])).toBeInTheDocument();
    expect(calls).toBe(1);
    expect(within(cvCard()).getByRole('button', { name: 'Upload CV' })).toHaveFocus();
    expect(within(cvCard()).getByText('No CV yet')).toBeInTheDocument();
  });

  it.each(CV_REFUSALS.filter((code) => !['cvs.changed', 'cvs.already-exists', 'cvs.no-text'].includes(code)))('announces the refusal %s by its own message', async (code) => {
    show();
    server.use(http.post(CV_URL, () => problem(code === 'cvs.unreadable' ? 500 : code === 'cvs.retention-ended' ? 409 : 400, code)));

    await within(await screen.findByRole('region', { name: 'CV' })).findByText('No CV yet');
    choose(pdf());

    const text = (en.errors.cvs as Record<string, string>)[code.slice('cvs.'.length)];
    expect(text).toBeTruthy();
    expect(await within(status()).findByText(text)).toHaveClass('form-message-error');
    expect(within(cvCard()).queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument();
  });

  it('refuses a file over 5 MB before sending it, with the too-large message (VERIFY F1)', async () => {
    let posted = 0;
    show();
    server.use(http.post(CV_URL, () => {
      posted += 1;
      return problem(400, 'cvs.too-large');
    }));

    await within(await screen.findByRole('region', { name: 'CV' })).findByText('No CV yet');
    choose(new File([new Uint8Array(5 * 1024 * 1024 + 1)], 'cv.pdf', { type: 'application/pdf' }));

    expect(await within(status()).findByText('The file is larger than 5 MB. Choose a smaller file.')).toHaveClass('form-message-error');
    expect(posted).toBe(0);
    choose(new File([new Uint8Array(5 * 1024 * 1024)], 'cv.pdf', { type: 'application/pdf' }));
    await waitFor(() => expect(posted).toBe(1));
  });

  it('answers a server error with a general message', async () => {
    show();
    server.use(http.post(CV_URL, () => new HttpResponse(null, { status: 502 })));

    await within(await screen.findByRole('region', { name: 'CV' })).findByText('No CV yet');
    choose(pdf());

    expect(await within(status()).findByText('The CV could not be saved. Please try again.')).toBeInTheDocument();
  });

  it('shows the masked evidence text as a disclosure: page headings, line breaks and markup as written, and the residual-risk line', async () => {
    show({ cv: aCv() });
    const person = userEvent.setup();

    const toggle = await within(await screen.findByRole('region', { name: 'CV' })).findByRole('button', { name: 'Show masked evidence text' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    const region = document.getElementById(toggle.getAttribute('aria-controls')!)!;
    expect(region).not.toBeVisible();
    await person.click(toggle);

    const text = await screen.findByRole('region', { name: 'Masked evidence text' });
    expect(text).toHaveAttribute('tabindex', '0');
    expect(toggle).toHaveAttribute('aria-expanded', 'true');
    expect(toggle).toHaveTextContent('Hide masked evidence text');
    expect(within(text).getAllByRole('heading', { level: 4 }).map((h) => h.textContent)).toEqual(['Page 1', 'Page 2']);
    expect(within(text).getByText(/Kıdemli Muhasebe Uzmanı/).textContent).toBe('[name] [name]\nKıdemli Muhasebe Uzmanı\n[e-mail] · [phone]');
    expect(within(text).getByText(/IFRS/).textContent).toContain('<b>IFRS</b>');
    expect(text.querySelector('b')).toBeNull();
    expect(within(text).getByText(/Other identifying details may remain/)).toHaveTextContent(
      'Name, contact data, links, address and personal details are replaced automatically. Other identifying details may remain — check before use.',
    );
    await person.click(toggle);
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    expect(region).not.toBeVisible();
  });

  it('shows a DOCX without pages and its text without page headings', async () => {
    show({ cv: aCv({ format: 'Docx', pageCount: null }) });
    server.use(http.get(`${CV_URL}/cv-1/evidence-text`, () => HttpResponse.json({ cvId: 'cv-1', format: 'Docx', sections: [{ number: 1, text: 'Deneyim\nBeceriler' }] })));
    const person = userEvent.setup();

    await within(await screen.findByRole('region', { name: 'CV' })).findByText('DOCX');
    expect(termsOf(cvCard()).map(([term]) => term)).toEqual(['Format', 'Size', 'Uploaded', 'Text']);
    await person.click(within(cvCard()).getByRole('button', { name: 'Show masked evidence text' }));

    const text = await screen.findByRole('region', { name: 'Masked evidence text' });
    expect(within(text).queryAllByRole('heading')).toEqual([]);
    expect(within(text).getByText(/Deneyim/).textContent).toBe('Deneyim\nBeceriler');
  });

  it('shows No text found in amber with the engine notice, no masked text, and still offers the original', async () => {
    show({ cv: aCv({ textState: 'NoTextFound' }) });

    const badge = await within(await screen.findByRole('region', { name: 'CV' })).findByText('No text found');
    expect(badge).toHaveClass('status-badge', 'cv-text-NoTextFound');
    expect(within(cvCard()).getByText('The engine cannot read this CV. Upload a text-based PDF or DOCX.')).toBeInTheDocument();
    expect(within(cvCard()).queryByRole('button', { name: 'Show masked evidence text' })).not.toBeInTheDocument();
    expect(within(cvCard()).getByRole('button', { name: 'Download original' })).toBeInTheDocument();
  });

  it('downloads the original under the name the server gives it', async () => {
    const createObjectURL = vi.fn(() => 'blob:cv');
    Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() });
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
    show({ cv: aCv() });
    const person = userEvent.setup();

    await person.click(await within(await screen.findByRole('region', { name: 'CV' })).findByRole('button', { name: 'Download original' }));

    await waitFor(() => expect(click).toHaveBeenCalledTimes(1));
    const link = click.mock.contexts[0] as HTMLAnchorElement;
    expect(link.download).toBe('A-0001-cv.pdf');
    expect(link.href).toBe('blob:cv');
    expect(createObjectURL).toHaveBeenCalledTimes(1);
  });

  it('replaces a CV with a chosen file at once and announces it', async () => {
    const { organization } = show({ cv: aCv() });
    const person = userEvent.setup();

    await person.click(await within(await screen.findByRole('region', { name: 'CV' })).findByRole('button', { name: 'Replace CV' }));
    choose(docx());

    await waitFor(() => expect(termsOf(cvCard())[0]).toEqual(['Format', 'DOCX']));
    expect(status()).toHaveTextContent('CV replaced.');
    expect(organization.requests.at(-1)?.path).toBe(`${CV_URL}/cv-1/replace`);
  });

  it('refuses a replace of a CV changed meanwhile, with Reload that shows the current CV', async () => {
    const { organization } = show({ cv: aCv() });
    const person = userEvent.setup();

    await within(await screen.findByRole('region', { name: 'CV' })).findByText('PDF');
    organization.cvs()['cand-1'] = aCv({ cvId: 'cv-9', format: 'Docx', pageCount: null });
    await person.click(within(cvCard()).getByRole('button', { name: 'Replace CV' }));
    choose(pdf());

    expect(await within(status()).findByText(en.errors.cvs.changed)).toBeInTheDocument();
    await person.click(within(cvCard()).getByRole('button', { name: 'Reload' }));

    await waitFor(() => expect(termsOf(cvCard())[0]).toEqual(['Format', 'DOCX']));
    await waitFor(() => expect(screen.getByRole('heading', { name: 'CV', level: 3 })).toHaveFocus());
    expect(within(cvCard()).queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument();
  });

  it('removes a CV after confirming in the dialog, then shows "No CV yet" and focuses the card', async () => {
    show({ cv: aCv() });
    const person = userEvent.setup();

    const remove = await within(await screen.findByRole('region', { name: 'CV' })).findByRole('button', { name: 'Remove' });
    await person.click(remove);
    const dialog = await screen.findByRole('dialog', { name: 'Remove CV' });
    expect(dialog).toHaveTextContent('Remove the CV of A-0001? The file and its evidence text are deleted.');
    const confirm = within(dialog).getByRole('button', { name: 'Remove' });
    await waitFor(() => expect(confirm).toHaveFocus());
    await person.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await waitFor(() => expect(remove).toHaveFocus());

    await person.click(remove);
    await person.click(within(await screen.findByRole('dialog', { name: 'Remove CV' })).getByRole('button', { name: 'Remove' }));

    expect(await within(cvCard()).findByText('No CV yet')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(status()).toHaveTextContent('CV removed.');
    await waitFor(() => expect(screen.getByRole('heading', { name: 'CV', level: 3 })).toHaveFocus());
  });

  it('keeps the remove dialog open while removing, its busy button focused, and refuses a CV changed meanwhile with Reload', async () => {
    show({ cv: aCv() });
    server.use(
      http.delete(`${CV_URL}/cv-1`, async () => {
        await delay(150);
        return problem(409, 'cvs.changed');
      }),
    );
    const person = userEvent.setup();

    await person.click(await within(await screen.findByRole('region', { name: 'CV' })).findByRole('button', { name: 'Remove' }));
    const dialog = await screen.findByRole('dialog', { name: 'Remove CV' });
    await person.click(within(dialog).getByRole('button', { name: 'Remove' }));

    const busy = within(dialog).getByRole('button', { name: 'Removing…' });
    expect(busy).toHaveAttribute('aria-disabled', 'true');
    expect(busy).toHaveFocus();
    await person.keyboard('{Escape}');
    expect(screen.getByRole('dialog')).toBeInTheDocument();

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('This CV was replaced or removed meanwhile. Nothing was removed. Reload to see the current CV.');
    await person.click(within(dialog).getByRole('button', { name: 'Reload' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(await within(cvCard()).findByText('PDF')).toBeInTheDocument();
  });

  it('keeps the dialog with a message on a server error', async () => {
    show({ cv: aCv() });
    server.use(http.delete(`${CV_URL}/cv-1`, () => new HttpResponse(null, { status: 500 })));
    const person = userEvent.setup();

    await person.click(await within(await screen.findByRole('region', { name: 'CV' })).findByRole('button', { name: 'Remove' }));
    const dialog = await screen.findByRole('dialog', { name: 'Remove CV' });
    await person.click(within(dialog).getByRole('button', { name: 'Remove' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('The CV could not be removed. Please try again.');
    expect(within(dialog).getByRole('button', { name: 'Remove' })).toBeInTheDocument();
  });

  it('after the retention end offers only Remove and shows nothing of the CV', async () => {
    show({ candidate: aCandidate({ retentionEnded: true, retentionEndsOn: '2026-12-04' }), cv: aCv() });

    expect(await within(await screen.findByRole('region', { name: 'CV' })).findByText('Retention period ended — the CV can only be removed')).toBeInTheDocument();
    expect(within(cvCard()).getAllByRole('button').map((b) => b.textContent)).toEqual(['Remove']);
    expect(cvCard().querySelector('dl')).toBeNull();
  });

  it('after the retention end without a CV offers no upload', async () => {
    show({ candidate: aCandidate({ retentionEnded: true, retentionEndsOn: '2026-12-04' }) });

    expect(await within(await screen.findByRole('region', { name: 'CV' })).findByText('Retention period ended — no CV can be uploaded')).toBeInTheDocument();
    expect(within(cvCard()).queryAllByRole('button')).toEqual([]);
  });

  it('says when the CV cannot be loaded and tries again', async () => {
    let failures = 1;
    show();
    server.use(http.get(CV_URL, () => (failures-- > 0 ? new HttpResponse(null, { status: 500 }) : undefined)));
    const person = userEvent.setup();

    expect(await within(await screen.findByRole('region', { name: 'CV' })).findByText('The CV could not be loaded.')).toBeInTheDocument();
    await person.click(within(cvCard()).getByRole('button', { name: 'Try again' }));

    expect(await within(cvCard()).findByText('No CV yet')).toBeInTheDocument();
  });

  it('works in Turkish', async () => {
    const { i18n, container, missingKeys } = show({ cv: aCv({ textState: 'NoTextFound' }) });
    await i18n.changeLanguage('tr');

    const card = await screen.findByRole('region', { name: 'Özgeçmiş' });
    await waitFor(() => expect(termsOf(card)).toEqual([
      ['Biçim', 'PDF'],
      ['Boyut', '245 kB'],
      ['Sayfa', '2'],
      ['Yüklenme', '4 Ara 2026, Sena Specialist tarafından'],
      ['Metin', 'Metin bulunamadı'],
    ]));
    expect(within(card).getByText('Motor bu özgeçmişi okuyamaz. Metin tabanlı bir PDF veya DOCX yükleyin.')).toBeInTheDocument();
    expect(within(card).getAllByRole('button').map((b) => b.textContent)).toEqual(['Orijinali indir', 'Özgeçmişi değiştir', 'Kaldır']);
    expect(within(card).getByRole('button', { name: 'Özgeçmişi değiştir' })).toHaveAccessibleDescription('PDF veya DOCX, en fazla 5 MB ve 20 sayfa');
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });

  it('uses distinct Turkish verbs for upload, sending, refresh and loading (VERIFY F7)', async () => {
    const { i18n } = show();
    await i18n.changeLanguage('tr');
    const tr = (key: string) => i18n.t(key, { lng: 'tr' });

    expect([tr('cv.upload'), tr('cv.uploadingShort'), tr('cv.uploading'), tr('cv.reload'), tr('cv.loading')]).toEqual([
      'Özgeçmiş yükle',
      'Gönderiliyor…',
      'Gönderiliyor ve okunuyor…',
      'Yenile',
      'Özgeçmiş bilgileri alınıyor…',
    ]);
    // VERIFY R2-F7: loading never shares the upload verb.
    expect(tr('cv.loading')).not.toMatch(/yükl/i);
    expect(tr('cv.evidence.loading')).not.toMatch(/yükl/i);
    for (const key of ['errors.cvs.already-exists', 'errors.cvs.changed', 'cv.remove.changed']) {
      expect(tr(key)).toContain('Yenile’ye basın');
      expect(tr(key)).not.toMatch(/yeniden yükle/i);
    }
  });

  it('names the file kind in the unpacking refusals and asks for an unprotected copy (VERIFY R2-F6, spec Revision 1)', async () => {
    const { i18n } = show();
    for (const lng of ['en', 'tr']) {
      await i18n.changeLanguage(lng);
      expect(i18n.t('errors.cvs.pdf-limits')).toContain('PDF');
      expect(i18n.t('errors.cvs.pdf-limits')).not.toContain('DOCX');
      expect(i18n.t('errors.cvs.archive-limits')).toContain('DOCX');
      expect(i18n.t('errors.cvs.archive-limits')).not.toContain('PDF');
    }
    expect(i18n.t('errors.cvs.protected', { lng: 'en' })).toBe('The PDF is password-protected or encrypted and was not read. Ask the candidate for an unprotected copy and upload that.');
    expect(i18n.t('errors.cvs.protected', { lng: 'tr' })).toBe('PDF parolalı ya da şifreli olduğu için okunmadı. Adaydan korumasız bir kopya isteyip onu yükleyin.');
  });

  it('has a Turkish message for every refusal', async () => {
    const { i18n } = show();
    await i18n.changeLanguage('tr');
    for (const code of CV_REFUSALS) {
      expect(i18n.exists(`errors.cvs.${code.slice('cvs.'.length)}`, { lng: 'tr', fallbackLng: [] })).toBe(true);
    }
  });
});
