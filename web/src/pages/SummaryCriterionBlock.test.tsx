import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { aFinding, SUMMARY_BLOCKS } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderWithText } from '../test/renderWithText';
import type { SummaryBlock } from './summaryApi';
import { SummaryCriterionBlock } from './SummaryCriterionBlock';

const [differing, open, overridden] = SUMMARY_BLOCKS;

const article = (name: string | RegExp) => screen.getByRole('article', { name });

describe('Candidate summary block (spec 0019, AC-1, AC-2, AC-3, AC-6)', () => {
  it('is an article named by its criterion, with the verdict as a word and every finding attributed, never weighed', async () => {
    await renderWithText(<SummaryCriterionBlock block={differing} evidence="Assessed" businessId="A-0001" />);

    const block = article(/^5\+ years of backend development in C#/);
    expect(within(block).getByRole('heading', { level: 4 })).toHaveTextContent('5+ years of backend development in C# Must-have');
    expect(within(block).getByText('Met', { selector: '.verdict-pill' })).toBeInTheDocument();
    expect(within(block).getByText('Findings differ')).toHaveClass('summary-flag');
    expect(within(block).queryByText('Still open')).not.toBeInTheDocument();
    const findings = within(block).getByRole('list', { name: 'Interview findings: 5+ years of backend development in C#' });
    expect(within(findings).getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'Hilal Hiring · interviewed Dec 4, 2026 Not metCould not name a production service they owned.',
      'Sena Specialist · interviewed Dec 3, 2026 MetNamed two services and their daily load.',
    ]);
    expect(within(block).queryByText(/of 2|majority|\d+ ?%/)).not.toBeInTheDocument();
  });

  it('marks a person’s verdict and shows the engine’s when it differs; Show evidence holds the note with author and time', async () => {
    await renderWithText(<SummaryCriterionBlock block={overridden} evidence="Assessed" businessId="A-0001" />);

    const block = article(/^React experience/);
    expect(within(block).getByText('by a person')).toBeInTheDocument();
    const engine = within(block).getByText('Engine:').closest('p')!;
    expect(engine).toHaveTextContent('Engine: Not met');
    expect(within(block).getByText('No interview recorded yet')).toBeInTheDocument();
    expect(within(block).queryByRole('button', { name: /^Interview questions/ })).not.toBeInTheDocument();

    await userEvent.click(within(block).getByRole('button', { name: 'Show evidence: React experience, #A-0001' }));

    expect(within(block).getByText('“Front end: none”')).toBeInTheDocument();
    expect(within(block).getByText('Only server-side work is listed.')).toBeInTheDocument();
    expect(within(block).getByText(/Built the team’s admin screens in React\. · Mert Manager/)).toBeInTheDocument();
  });

  it('shows the engine’s verdict once, beside the verdict, also with Show evidence open (VERIFY round 1, Info-1)', async () => {
    await renderWithText(<SummaryCriterionBlock block={overridden} evidence="Assessed" businessId="A-0001" />);
    const block = article(/^React experience/);

    await userEvent.click(within(block).getByRole('button', { name: 'Show evidence: React experience, #A-0001' }));

    expect(within(block).getAllByText('Engine:')).toHaveLength(1);
    expect(within(block).getByText('Engine:').closest('p')).toHaveClass('summary-engine');
    expect(within(block).getByText('“Front end: none”')).toBeInTheDocument();
  });

  it('opens Interview questions to the kit’s questions with their listen-for lines and keeps focus on the button', async () => {
    await renderWithText(<SummaryCriterionBlock block={open} evidence="Assessed" businessId="A-0001" />);

    const button = screen.getByRole('button', { name: 'Interview questions (1): Kubernetes in production' });
    expect(button).toHaveTextContent('Interview questions (1)');
    expect(button).toHaveAttribute('aria-expanded', 'false');
    const panel = document.getElementById(button.getAttribute('aria-controls')!)!;
    expect(panel).not.toBeVisible();

    button.focus();
    await userEvent.keyboard('{Enter}');

    expect(button).toHaveAttribute('aria-expanded', 'true');
    expect(button).toHaveFocus();
    expect(within(panel).getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'Which clusters did you run in production, and how large were they?Listen for: Names the cluster size, the upgrades and an incident.',
    ]);
    expect(screen.getByText('Still open')).toBeInTheDocument();
  });

  it.each([
    ['NotAssessed', 'Not assessed'],
    ['Assessed', 'Not assessed'],
    ['CvReplaced', 'No verdict shown — the evidence was deleted'],
    ['CvRemoved', 'No verdict shown — the evidence was deleted'],
  ] as const)('without a verdict (%s) says “%s” and offers no evidence', async (evidence, line) => {
    const block: SummaryBlock = { ...open, evidence: null };
    await renderWithText(<SummaryCriterionBlock block={block} evidence={evidence} businessId="A-0001" />);

    expect(screen.getByText(line)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Show evidence/ })).not.toBeInTheDocument();
    expect(document.querySelector('.verdict-pill')).toBeNull();
  });

  it('marks a finding recorded before the current assessment', async () => {
    await renderWithText(<SummaryCriterionBlock block={{ ...open, findings: [aFinding({ beforeAssessment: true })] }} evidence="Assessed" businessId="A-0001" />);

    expect(screen.getByRole('listitem')).toHaveTextContent('Recorded before the current assessment');
  });

  it('shows every text in Turkish with no raw or missing key', async () => {
    const { container, missingKeys } = await renderWithText(<SummaryCriterionBlock block={{ ...overridden, stillOpen: true, findingsDiffer: true, questions: open.questions, findings: open.findings }} evidence="Assessed" businessId="A-0001" />, 'tr');

    expect(screen.getByText('insan kararı')).toBeInTheDocument();
    expect(screen.getByText('Motor:')).toBeInTheDocument();
    expect(screen.getByText('Hâlâ açık')).toBeInTheDocument();
    expect(screen.getByText('Bulgular farklı')).toBeInTheDocument();
    expect(screen.getByText('Özgeçmiş kanıtı')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Mülakat soruları (1): React experience' })).toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Mülakat bulguları: React experience' })).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });
});
