import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { aCandidate, candidateOrganization, hilal, meReturns, mert, problem, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { CANDIDATES_URL, type CandidateApplication } from './candidateApi';

const applications: CandidateApplication[] = [
  { id: 'app-2', positionId: 'p-2', positionBusinessId: 'POZ-2026-002', positionTitle: 'Designer', stage: 'Screening', appliedAt: '2026-12-04T15:00:00Z' },
  { id: 'app-1', positionId: 'p-1', positionBusinessId: 'POZ-2026-001', positionTitle: 'Backend Developer', stage: 'Screening', appliedAt: '2026-12-01T09:00:00Z' },
];

function show(candidate = aCandidate(), user = sena) {
  server.use(sessionContinues(), meReturns(user), ...candidateOrganization({ candidates: [candidate] }).handlers);
  return renderApp(undefined, { route: `/candidates/${candidate.id}` });
}

const card = (name: string) => screen.getByRole('region', { name });
const termsOf = (region: HTMLElement) => Array.from(region.querySelectorAll('dt')).map((dt) => [dt.textContent, dt.nextElementSibling?.textContent]);

describe('Candidate record (spec 0010, AC-4, AC-6, AC-10)', () => {
  it.each([sena, mert])('shows $role the contact card, the KVKK card and the applications, newest first', async (user) => {
    show(aCandidate({ applications }), user);

    expect(await screen.findByRole('heading', { name: 'Ayşe Yılmaz — A-0001', level: 2 })).toBeInTheDocument();
    expect(termsOf(card('Contact'))).toEqual([
      ['E-mail', 'ayse@example.test'],
      ['Phone', '+90 532 123 45 67'],
      ['Source', 'Referral'],
      ['Added on', 'Dec 4, 2026'],
    ]);
    expect(termsOf(card('KVKK'))).toEqual([
      ['Consent', 'Givensince Nov 20, 2026'],
      ['Retention end', 'Dec 5, 2027'],
    ]);
    expect(within(card('KVKK')).getByText('Given')).toHaveClass('status-badge', 'consent-status-Given');
    expect(within(card('KVKK')).getByRole('button', { name: 'Record consent change' })).toBeInTheDocument();
    const list = card('Applications · 2 in total');
    const rows = within(list).getAllByRole('listitem');
    expect(rows.map((row) => row.textContent)).toEqual(['POZ-2026-002 DesignerScreeningApplied Dec 4, 2026', 'POZ-2026-001 Backend DeveloperScreeningApplied Dec 1, 2026']);
    expect(within(rows[0]).getByRole('link', { name: 'POZ-2026-002 Designer' })).toHaveAttribute('href', '/positions/p-2');
    expect(within(rows[0]).getByText('Screening')).toHaveClass('status-badge', 'stage-badge');
    expect(within(list).getByRole('button', { name: 'Add to position' })).not.toHaveAttribute('aria-disabled');
  });

  it('shows a candidate without e-mail, with consent not given and no applications', async () => {
    show(aCandidate({ email: null, consentStatus: 'NotGiven', consentDate: null }));

    await screen.findByRole('heading', { name: 'Ayşe Yılmaz — A-0001', level: 2 });
    expect(termsOf(card('Contact'))[0]).toEqual(['E-mail', 'None']);
    expect(termsOf(card('KVKK'))[0]).toEqual(['Consent', 'Not given']);
    expect(within(card('KVKK')).getByText('Not given')).toHaveClass('consent-status-NotGiven');
    expect(within(card('Applications')).getByText('No applications yet.')).toBeInTheDocument();
  });

  it('shows Withdrawn in amber with its date', async () => {
    show(aCandidate({ consentStatus: 'Withdrawn', consentDate: '2026-12-01' }));

    await screen.findByRole('heading', { level: 2, name: /A-0001/ });
    expect(within(card('KVKK')).getByText('Withdrawn')).toHaveClass('consent-status-Withdrawn');
    expect(termsOf(card('KVKK'))[0]).toEqual(['Consent', 'Withdrawnsince Dec 1, 2026']);
  });

  it('shows an ended retention in red and makes Add to position unavailable, saying why', async () => {
    show(aCandidate({ retentionEndsOn: '2026-12-04', retentionEnded: true }));
    const user = userEvent.setup();

    await screen.findByRole('heading', { level: 2, name: /A-0001/ });
    expect(within(card('KVKK')).getByText('Retention period ended')).toHaveClass('status-badge', 'retention-ended');
    const add = within(card('Applications')).getByRole('button', { name: 'Add to position' });
    expect(add).toHaveAttribute('aria-disabled', 'true');
    expect(add).toHaveAccessibleDescription('The retention period has ended, so this candidate cannot be added to a position.');
    await user.click(add);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(add).toHaveFocus();
  });

  it('shows a name with markup as written, never interpreted', async () => {
    show(aCandidate({ fullName: '<i>Italic</i> & <script>x</script>' }));

    expect(await screen.findByRole('heading', { level: 2, name: '<i>Italic</i> & <script>x</script> — A-0001' })).toBeInTheDocument();
    expect(document.querySelector('.candidate-details-page i, .candidate-details-page script')).toBeNull();
  });

  it('shows the loading state', async () => {
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.get(`${CANDIDATES_URL}/:id`, async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );
    renderApp(undefined, { route: '/candidates/cand-1' });

    expect(await screen.findByText('Loading the candidate…')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 2 })).toHaveTextContent('Candidate record');
  });

  it('shows not found for an unknown or another organization’s candidate', async () => {
    server.use(sessionContinues(), meReturns(sena), ...candidateOrganization().handlers);
    renderApp(undefined, { route: '/candidates/unknown' });

    expect(await screen.findByText('This candidate does not exist.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to candidates' })).toHaveAttribute('href', '/candidates');
  });

  it('shows the error state and retries', async () => {
    server.use(sessionContinues(), meReturns(sena), http.get(`${CANDIDATES_URL}/:id`, () => HttpResponse.error()));
    renderApp(undefined, { route: '/candidates/cand-1' });
    const user = userEvent.setup();

    expect(await screen.findByText('The candidate could not be loaded.')).toBeInTheDocument();
    server.use(...candidateOrganization().handlers);
    await user.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('heading', { name: 'Ayşe Yılmaz — A-0001', level: 2 })).toBeInTheDocument();
  });

  it('shows the no-permission state to a Hiring Manager', async () => {
    server.use(sessionContinues(), meReturns(hilal), http.get(`${CANDIDATES_URL}/:id`, () => problem(403, 'auth.forbidden')));
    renderApp(undefined, { route: '/candidates/cand-1' });

    expect(await screen.findByText('Only HR Specialists and HR Managers can see candidates.')).toHaveClass('no-permission');
    expect(screen.queryByRole('button', { name: 'Record consent change' })).not.toBeInTheDocument();
  });

  it('works in Turkish', async () => {
    const { i18n, container, missingKeys } = show(aCandidate({ applications, retentionEnded: true }));
    await i18n.changeLanguage('tr');

    await screen.findByRole('heading', { name: 'Ayşe Yılmaz — A-0001', level: 2 });
    expect(termsOf(card('İletişim'))[2]).toEqual(['Kaynak', 'Tavsiye']);
    expect(termsOf(card('KVKK'))).toEqual([
      ['Açık rıza', 'Verildi20 Kas 2026 tarihinden beri'],
      ['Saklama sonu', '5 Ara 2027Saklama süresi doldu'],
    ]);
    expect(within(card('Başvurular · toplam 2')).getAllByText('Ön değerlendirme')).toHaveLength(2);
    expect(screen.getByRole('button', { name: 'Pozisyona ekle' })).toHaveAccessibleDescription('Saklama süresi dolduğu için bu aday bir pozisyona eklenemez.');
    expect(screen.getByRole('button', { name: 'Açık rıza değişikliği kaydet' })).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });
});

describe('Candidate record of an imported candidate (spec 0022, AC-1, AC-9)', () => {
  it('reads "Added on <date> · by CSV import" in English and Turkish', async () => {
    const { i18n, container, missingKeys } = show(aCandidate({ addedByImport: true }));

    await screen.findByRole('heading', { name: 'Ayşe Yılmaz — A-0001', level: 2 });
    expect(termsOf(card('Contact'))[3]).toEqual(['Added on', 'Dec 4, 2026 · by CSV import']);

    await i18n.changeLanguage('tr');
    expect(await screen.findByText(/· CSV içe aktarımıyla$/)).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });

  it('shows the date alone for a candidate recorded by hand', async () => {
    show(aCandidate({ addedByImport: false }));

    await screen.findByRole('heading', { name: 'Ayşe Yılmaz — A-0001', level: 2 });
    expect(termsOf(card('Contact'))[3]).toEqual(['Added on', 'Dec 4, 2026']);
    expect(screen.queryByText(/by CSV import/)).not.toBeInTheDocument();
  });
});
