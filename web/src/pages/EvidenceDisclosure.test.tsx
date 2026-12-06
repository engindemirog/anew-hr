import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { aMatchRow, cellsOf } from '../test/handlers';
import { renderWithText } from '../test/renderWithText';
import { EvidenceDisclosure } from './EvidenceDisclosure';

const human = { verdict: 'Met' as const, note: 'Ran clusters at the previous job.', actorName: 'Mert Manager', at: '2026-12-05T09:45:00Z' };
const day = (iso: string, language = 'en') => new Intl.DateTimeFormat(language, { dateStyle: 'medium' }).format(new Date(iso));

describe('Show evidence (spec 0017, AC-2, AC-7)', () => {
  it('is closed by default, opens to exactly the stored passages with their source and the explanation, and closes again keeping focus', async () => {
    const [cell] = cellsOf([aMatchRow({ passages: [{ text: 'Backend developer, C# and .NET (2018 – 2024)', page: 2 }, { text: 'Team lead of four', page: null }] })]);
    await renderWithText(<EvidenceDisclosure cell={cell} criterion="5+ years of C#" businessId="A-0001" />);

    const button = screen.getByRole('button', { name: 'Show evidence: 5+ years of C#, #A-0001' });
    expect(button).toHaveAttribute('aria-expanded', 'false');
    const panel = document.getElementById(button.getAttribute('aria-controls')!)!;
    expect(panel).not.toBeVisible();
    expect(screen.queryByText(/Six years/)).not.toBeInTheDocument();

    await userEvent.click(button);

    expect(button).toHaveAttribute('aria-expanded', 'true');
    expect(button).toHaveAccessibleName('Hide evidence: 5+ years of C#, #A-0001');
    expect(button).toHaveFocus();
    expect(panel).toBeVisible();
    const quotes = panel.querySelectorAll('blockquote');
    expect([...quotes].map((q) => q.textContent)).toEqual(['“Backend developer, C# and .NET (2018 – 2024)”— CV, page 2', '“Team lead of four”— CV']);
    expect(screen.getByText('Six years of backend work in C# are listed.')).toBeInTheDocument();
    expect(screen.queryByText(/^Engine:/)).not.toBeInTheDocument();

    await userEvent.keyboard('{Enter}');
    expect(button).toHaveAttribute('aria-expanded', 'false');
    expect(button).toHaveFocus();
    expect(panel).not.toBeVisible();
  });

  it('shows the passage-not-found line for a row shown as uncertain', async () => {
    const [cell] = cellsOf([aMatchRow({ verdict: 'Uncertain', passageNotFound: true, passages: [] })]);
    await renderWithText(<EvidenceDisclosure cell={cell} criterion="Kubernetes" businessId="A-0002" />);

    await userEvent.click(screen.getByRole('button', { name: 'Show evidence: Kubernetes, #A-0002' }));

    expect(screen.getByText('The engine’s passage was not found in the CV, so this row is shown as uncertain.')).toBeInTheDocument();
    expect(document.querySelectorAll('blockquote')).toHaveLength(0);
  });

  it('shows the engine’s verdict when a person’s differs, and the person’s note with author and time', async () => {
    const [cell] = cellsOf([aMatchRow({ verdict: 'NotMet', humanVerdict: human })]);
    await renderWithText(<EvidenceDisclosure cell={cell} criterion="Kubernetes" businessId="A-0002" />);

    await userEvent.click(screen.getByRole('button', { name: /^Show evidence/ }));

    expect(document.querySelector('.comparison-engine')).toHaveTextContent('Engine: Not met');
    expect(document.querySelector('.match-human')).toHaveTextContent(`Human verdict: Met — Ran clusters at the previous job. · Mert Manager, ${day(human.at)}`);
  });

  it('shows no engine line when the person agrees with the engine, but still the note', async () => {
    const [cell] = cellsOf([aMatchRow({ verdict: 'Met', humanVerdict: human })]);
    await renderWithText(<EvidenceDisclosure cell={cell} criterion="Kubernetes" businessId="A-0002" />);

    await userEvent.click(screen.getByRole('button', { name: /^Show evidence/ }));

    expect(document.querySelector('.comparison-engine')).toBeNull();
    expect(document.querySelector('.match-human')).toHaveTextContent('Ran clusters at the previous job.');
  });

  it('speaks Turkish', async () => {
    const [cell] = cellsOf([aMatchRow({ verdict: 'NotMet', humanVerdict: human })]);
    const { missingKeys } = await renderWithText(<EvidenceDisclosure cell={cell} criterion="Kubernetes" businessId="A-0002" />, 'tr');

    await userEvent.click(screen.getByRole('button', { name: 'Kanıtı göster: Kubernetes, #A-0002' }));

    expect(screen.getByRole('button', { name: 'Kanıtı gizle: Kubernetes, #A-0002' })).toHaveTextContent('Kanıtı gizle');
    expect(document.querySelector('.comparison-engine')).toHaveTextContent('Motor: Karşılamıyor');
    expect(document.querySelector('blockquote footer')).toHaveTextContent('— özgeçmiş, sayfa 2');
    expect(missingKeys).toEqual([]);
  });
});
