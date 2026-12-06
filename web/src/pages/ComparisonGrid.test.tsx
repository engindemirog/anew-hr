import { screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { aColumn, aMatchRow, anApplication, cellsOf, COMPARISON_CRITERIA, MATCH_ROWS } from '../test/handlers';
import { renderWithText } from '../test/renderWithText';
import { ComparisonGrid } from './ComparisonGrid';
import type { ComparisonView } from './comparisonApi';

const app = (id: string, businessId: string, archived = false) => anApplication({ id, candidateBusinessId: businessId, archived });
const human = { verdict: 'Met' as const, note: 'Checked in the interview.', actorName: 'Mert Manager', at: '2026-12-05T09:45:00Z' };

/** One comparison holding every column state of spec 0017 (AC-3). */
const view: ComparisonView = {
  positionId: 'p-1',
  positionBusinessId: 'POZ-2026-001',
  positionTitle: 'Backend Developer',
  criteria: COMPARISON_CRITERIA,
  columns: [
    aColumn(app('app-1', 'A-0001'), { cells: cellsOf(MATCH_ROWS.map((row, i) => (i === 1 ? aMatchRow({ ...row, humanVerdict: human }) : row))), summary: { met: 2, total: 3, uncertain: 0, byPerson: 1 } }),
    aColumn(app('app-2', 'A-0002', true), { earlierEngineVersion: true, cells: cellsOf(MATCH_ROWS.slice(0, 2)) }),
    aColumn(app('app-3', 'A-0003'), { state: 'NotAssessed', summary: null, cells: [] }),
    aColumn(app('app-4', 'A-0004'), { state: 'CvReplaced', summary: null, cells: [] }),
  ],
};

const heads = () => [...document.querySelectorAll('.comparison-details-row .comparison-head')] as HTMLElement[];

describe('Comparison grid (spec 0017, AC-2, AC-3, AC-7)', () => {
  it('is a captioned table: business ids as column headers, criteria as row headers, so a cell reads "criterion, candidate: verdict"', async () => {
    await renderWithText(<ComparisonGrid view={view} />);

    const table = screen.getByRole('table', { name: 'Criteria and candidates' });
    expect(within(table).getAllByRole('columnheader').map((th) => th.textContent)).toEqual(['Criterion', '#A-0001', '#A-0002', '#A-0003', '#A-0004']);
    expect(within(table).getAllByRole('rowheader').map((th) => th.textContent)).toEqual([
      '5+ years of backend development in C# Must-have',
      'Kubernetes in production Must-have',
      'React experience Nice-to-have',
    ]);
    expect(screen.getByRole('region', { name: 'Criteria and candidates' })).toHaveAttribute('tabindex', '0');
  });

  it('shows each cell’s verdict as a word, a person’s marked "by a person", and a missing row as "Not assessed"', async () => {
    await renderWithText(<ComparisonGrid view={view} />);

    const rows = within(screen.getByRole('table')).getAllByRole('row').slice(2);
    const cellText = (row: HTMLElement) => within(row).getAllByRole('cell').map((td) => td.querySelector('.comparison-verdict, .comparison-none')?.textContent);
    expect(cellText(rows[0])).toEqual(['Met', 'Met', 'No verdict shown', 'No verdict shown']);
    expect(cellText(rows[1])).toEqual(['Metby a person', 'Uncertain', 'No verdict shown', 'No verdict shown']);
    expect(cellText(rows[2])).toEqual(['Not met', 'Not assessed', 'No verdict shown', 'No verdict shown']);
    expect(within(rows[1]).getAllByRole('button').map((b) => b.getAttribute('aria-label'))).toEqual([
      'Show evidence: Kubernetes in production, #A-0001',
      'Show evidence: Kubernetes in production, #A-0002',
    ]);
  });

  it('heads each column with the masked profile, stage, archive state, the card’s summary or its state, the earlier version, and the link', async () => {
    await renderWithText(<ComparisonGrid view={view} />);

    expect(heads().map((h) => h.textContent)).toEqual([
      '[Masked profile]Screening2/3 met · 1 by a personOpen application',
      '[Masked profile]ScreeningArchived1/3 met · 1 uncertainMade with an earlier engine versionOpen application',
      '[Masked profile]ScreeningNot assessed yet.Open application',
      '[Masked profile]ScreeningThe CV was replaced, so this assessment’s evidence was deleted. No verdict is shown.Open application',
    ]);
    expect(within(heads()[2]).getByRole('link', { name: 'Open application #A-0003' })).toHaveAttribute('href', '/applications/app-3');
  });

  it.each([
    ['CvRemoved', 'The CV was removed, so this assessment’s evidence was deleted. No verdict is shown.'],
    ['RetentionEnded', 'Retention period ended — no evidence is shown.'],
  ] as const)('shows the %s state and no verdict', async (state, text) => {
    await renderWithText(<ComparisonGrid view={{ ...view, columns: [view.columns[0], aColumn(app('app-9', 'A-0009'), { state, summary: null, cells: [], earlierEngineVersion: state === 'CvRemoved' })] }} />);

    expect(heads()[1]).toHaveTextContent(text);
    expect(heads()[1].querySelector('.verdict-pill, .comparison-summary')).toBeNull();
    expect(heads()[1].querySelector('.comparison-earlier') !== null).toBe(state === 'CvRemoved');
  });

  it('shows the states and heads in Turkish', async () => {
    const { missingKeys } = await renderWithText(<ComparisonGrid view={view} />, 'tr');

    expect(screen.getByRole('table', { name: 'Kriterler ve adaylar' })).toBeInTheDocument();
    expect(heads()[0]).toHaveTextContent('[Maskeli profil]Ön değerlendirme2/3 karşılanıyor · 1 tanesi insan kararıBaşvuruyu aç');
    expect(heads()[3]).toHaveTextContent('Özgeçmiş değiştirildi; bu değerlendirmenin kanıtları silindi. Karar gösterilmez.');
    expect(screen.getAllByText('Karar gösterilmiyor').length).toBeGreaterThan(0);
    expect(screen.getByText('Değerlendirilmedi')).toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });
});
