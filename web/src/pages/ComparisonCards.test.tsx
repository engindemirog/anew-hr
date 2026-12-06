import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { aColumn, anApplication, cellsOf, COMPARISON_CRITERIA, MATCH_ROWS } from '../test/handlers';
import { renderWithText } from '../test/renderWithText';
import { ComparisonCards } from './ComparisonCards';
import type { ComparisonView } from './comparisonApi';

const view: ComparisonView = {
  positionId: 'p-1',
  positionBusinessId: 'POZ-2026-001',
  positionTitle: 'Backend Developer',
  criteria: COMPARISON_CRITERIA,
  columns: [
    aColumn(anApplication({ id: 'app-1', candidateBusinessId: 'A-0001' })),
    aColumn(anApplication({ id: 'app-2', candidateBusinessId: 'A-0002' }), { cells: cellsOf(MATCH_ROWS.slice(1)) }),
    aColumn(anApplication({ id: 'app-3', candidateBusinessId: 'A-0003' }), { state: 'RetentionEnded', summary: null, cells: [] }),
  ],
};

describe('Comparison cards below 768 px (spec 0017, Mobile, AC-7)', () => {
  it('lists the chosen candidates with their summary or state, then one card per criterion named by it', async () => {
    await renderWithText(<ComparisonCards view={view} />);

    const candidates = screen.getByRole('list', { name: 'Chosen candidates' });
    expect(within(candidates).getAllByRole('listitem').map((li) => li.textContent)).toEqual([
      '#A-0001[Masked profile]Screening1/3 met · 1 uncertainOpen application',
      '#A-0001'.replace('1', '2') + '[Masked profile]Screening1/3 met · 1 uncertainOpen application',
      '#A-0003[Masked profile]ScreeningRetention period ended — no evidence is shown.Open application',
    ]);
    expect(screen.getAllByRole('heading', { level: 3 }).map((h) => h.textContent)).toEqual([
      '5+ years of backend development in C# Must-have',
      'Kubernetes in production Must-have',
      'React experience Nice-to-have',
    ]);
    const first = screen.getByRole('list', { name: '5+ years of backend development in C#' });
    expect(within(first).getAllByRole('listitem').map((li) => li.textContent)).toEqual(['#A-0001MetShow evidence', '#A-0002Not assessed', '#A-0003No verdict shown']);
  });

  it('opens a candidate’s evidence on a card', async () => {
    await renderWithText(<ComparisonCards view={view} />);

    const card = screen.getByRole('list', { name: 'React experience' });
    await userEvent.click(within(card).getByRole('button', { name: 'Show evidence: React experience, #A-0002' }));

    expect(within(card).getByText('“Front end: none”')).toBeInTheDocument();
  });
});
