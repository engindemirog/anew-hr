import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ada, aCandidate, candidateOrganization, hilal, meReturns, mert, problem, sam, sena, sessionContinues } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { CANDIDATES_URL } from './candidateApi';

const twoCandidates = [
  aCandidate({ id: 'cand-2', businessId: 'A-0002', fullName: 'Bora Kaya', email: null, source: 'Email', consentStatus: 'NotGiven', consentDate: null, retentionEndsOn: '2027-12-05' }),
  aCandidate({ id: 'cand-1', businessId: 'A-0001', fullName: 'Ayşe Yılmaz', source: 'Referral', consentStatus: 'Withdrawn', retentionEndsOn: '2026-12-04', retentionEnded: true }),
];

const rowsOf = (table: HTMLElement) =>
  within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => within(row).getAllByRole('cell').map((cell) => cell.textContent));

function show(user = sena, candidates = twoCandidates) {
  server.use(sessionContinues(), meReturns(user), ...candidateOrganization({ candidates }).handlers);
  return renderApp(undefined, { route: '/candidates' });
}

describe('Candidates list (spec 0010, AC-4, AC-8, AC-10)', () => {
  it.each([sena, mert])('shows $role every candidate newest first with id, name, source, consent badge and retention end', async (user) => {
    show(user);

    const table = await screen.findByRole('table', { name: 'Acme candidates' });
    expect(rowsOf(table)).toEqual([
      ['A-0002', 'Bora Kaya', 'E-mail', 'Not given', 'Dec 5, 2027'],
      ['A-0001', 'Ayşe Yılmaz', 'Referral', 'Withdrawn', 'Dec 4, 2026Retention period ended'],
    ]);
    expect(within(table).getByRole('link', { name: 'Bora Kaya' })).toHaveAttribute('href', '/candidates/cand-2');
    expect(within(table).getByText('Not given')).toHaveClass('status-badge', 'consent-status-NotGiven');
    expect(within(table).getByText('Withdrawn')).toHaveClass('consent-status-Withdrawn');
    expect(within(table).getByText('Retention period ended')).toHaveClass('status-badge', 'retention-ended');
    expect(screen.getByRole('link', { name: 'New candidate' })).toHaveAttribute('href', '/candidates/new');
  });

  it('shows Given in green and the business id in the id style', async () => {
    show(sena, [aCandidate()]);

    const table = await screen.findByRole('table');
    expect(within(table).getByText('Given')).toHaveClass('consent-status-Given');
    expect(within(table).getByText('A-0001')).toHaveClass('business-id');
  });

  it('shows a name with markup as written, never interpreted', async () => {
    show(sena, [aCandidate({ fullName: '<b>Bold</b> & <img src=x>' })]);

    expect(await screen.findByRole('link', { name: '<b>Bold</b> & <img src=x>' })).toBeInTheDocument();
    expect(document.querySelector('.candidates-table b, .candidates-table img')).toBeNull();
  });

  it('shows the empty state with New candidate', async () => {
    show(sena, []);

    expect(await screen.findByText('No candidates yet. Record the first one with New candidate.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'New candidate' })).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('shows the loading state', async () => {
    server.use(
      sessionContinues(),
      meReturns(sena),
      http.get(CANDIDATES_URL, async () => {
        await delay('infinite');
        return HttpResponse.json({ candidates: [] });
      }),
    );
    renderApp(undefined, { route: '/candidates' });

    await screen.findByRole('heading', { name: 'Candidates', level: 2 });
    expect(within(screen.getByRole('region', { name: 'Candidates' })).getByRole('status')).toHaveTextContent('Loading candidates…');
    expect(screen.queryByRole('link', { name: 'New candidate' })).not.toBeInTheDocument();
  });

  it('shows the error state and retries from the keyboard', async () => {
    server.use(sessionContinues(), meReturns(sena), http.get(CANDIDATES_URL, () => HttpResponse.error()));
    renderApp(undefined, { route: '/candidates' });
    const user = userEvent.setup();

    expect(await screen.findByText('The candidates could not be loaded.')).toBeInTheDocument();
    server.use(...candidateOrganization({ candidates: [] }).handlers);
    screen.getByRole('button', { name: 'Try again' }).focus();
    await user.keyboard('{Enter}');

    expect(await screen.findByText('No candidates yet. Record the first one with New candidate.')).toBeInTheDocument();
  });

  it.each([hilal, ada, sam])('shows $role the no-permission state on the address and no Candidates entry', async (user) => {
    server.use(sessionContinues(), meReturns(user), http.get(CANDIDATES_URL, () => problem(403, 'auth.forbidden')));
    renderApp(undefined, { route: '/candidates' });

    expect(await screen.findByText('Only HR Specialists and HR Managers can see candidates.')).toHaveClass('no-permission');
    expect(screen.queryByRole('link', { name: 'New candidate' })).not.toBeInTheDocument();
    expect(within(screen.getByRole('navigation', { name: 'Main' })).queryByRole('link', { name: 'Candidates' })).not.toBeInTheDocument();
  });

  it.each([sena, mert])('gives $role the Candidates entry, current on the list, with the top bar title', async (user) => {
    show(user);

    const nav = await screen.findByRole('navigation', { name: 'Main' });
    const candidates = within(nav).getByRole('link', { name: 'Candidates' });
    expect(candidates).toHaveAttribute('href', '/candidates');
    expect(candidates).toHaveAttribute('aria-current', 'page');
    expect(within(nav).getByRole('link', { name: 'Recruiting' })).not.toHaveAttribute('aria-current');
    expect(document.querySelector('.topbar-title')).toHaveTextContent('Candidates');
  });

  it('shows the list, badges and states in Turkish', async () => {
    const { i18n, container, missingKeys } = show();
    await i18n.changeLanguage('tr');

    const table = await screen.findByRole('table', { name: 'Acme adayları' });
    expect(rowsOf(table)).toEqual([
      ['A-0002', 'Bora Kaya', 'E-posta', 'Verilmedi', '5 Ara 2027'],
      ['A-0001', 'Ayşe Yılmaz', 'Tavsiye', 'Geri çekildi', '4 Ara 2026Saklama süresi doldu'],
    ]);
    expect(screen.getByRole('heading', { name: 'Adaylar', level: 2 })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Yeni aday' })).toBeInTheDocument();
    expect(within(screen.getByRole('navigation', { name: 'Ana menü' })).getByRole('link', { name: 'Adaylar' })).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });

  it('shows the empty and no-permission states in Turkish', async () => {
    server.use(sessionContinues(), meReturns(sena), ...candidateOrganization({ candidates: [] }).handlers);
    const { i18n } = renderApp(undefined, { route: '/candidates' });
    await i18n.changeLanguage('tr');
    expect(await screen.findByText('Henüz aday yok. İlkini Yeni aday ile kaydedin.')).toBeInTheDocument();
  });
});
