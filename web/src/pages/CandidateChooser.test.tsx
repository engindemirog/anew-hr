import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { anApplication, cardOf } from '../test/handlers';
import { renderWithText } from '../test/renderWithText';
import { CandidateChooser } from './CandidateChooser';
import { inColumnOrder } from './comparisonApi';

const cards = [
  cardOf(anApplication({ id: 'app-2', candidateBusinessId: 'A-0002', stage: 'Interview', appliedAt: '2026-11-21T09:00:00Z' })),
  cardOf(anApplication({ id: 'app-1', candidateBusinessId: 'A-0001', appliedAt: '2026-11-20T09:00:00Z', archived: true })),
  cardOf(anApplication({ id: 'app-0', candidateBusinessId: 'A-0010', appliedAt: '2026-11-21T09:00:00.000Z' })),
];

describe('Choose candidates (spec 0017, AC-4, AC-7)', () => {
  it('orders the applications as the columns: added first, ties by business id', () => {
    expect(inColumnOrder(cards).map((c) => c.candidateBusinessId)).toEqual(['A-0001', 'A-0002', 'A-0010']);
  });

  it('is a fieldset with its legend and hint; each box is labelled with the masked card and works from the keyboard', async () => {
    const onToggle = vi.fn();
    await renderWithText(<CandidateChooser cards={inColumnOrder(cards)} chosen={['app-2']} onToggle={onToggle} />);

    const group = screen.getByRole('group', { name: 'Choose candidates' });
    expect(group.tagName).toBe('FIELDSET');
    expect(group).toHaveAccessibleDescription('Pick 2 to 4. 1 of 4 chosen.');
    expect(within(group).getByRole('checkbox', { name: '#A-0001 · [Masked profile] · Screening Archived' })).not.toBeChecked();
    expect(within(group).getByRole('checkbox', { name: /#A-0002/ })).toBeChecked();

    await userEvent.tab();
    await userEvent.keyboard(' ');
    expect(onToggle).toHaveBeenCalledWith('app-1', true);
  });

  it('announces the count and a refused fifth tick politely', async () => {
    await renderWithText(<CandidateChooser cards={cards} chosen={['app-1', 'app-2']} onToggle={() => undefined} refused={{ at: 1 }} />);

    const status = within(screen.getByRole('group')).getByRole('status');
    expect(status).toHaveAttribute('aria-live', 'polite');
    expect(status).toHaveTextContent('Pick 2 to 4. 2 of 4 chosen.Compare up to 4 candidates at a time.');
  });

  it('speaks Turkish', async () => {
    const { missingKeys } = await renderWithText(<CandidateChooser cards={cards} chosen={[]} onToggle={() => undefined} refused={{ at: 1 }} />, 'tr');

    expect(screen.getByRole('group', { name: 'Adayları seçin' })).toHaveAccessibleDescription('2 ile 4 arasında seçin. 4 adaydan 0 tanesi seçildi.');
    expect(screen.getByText('Aynı anda en fazla 4 aday karşılaştırılabilir.')).toBeInTheDocument();
    expect(missingKeys).toEqual([]);
  });
});
