import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

/** Every innermost rule (a selector list and its declarations). */
const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => ({ selectors: m[1].trim(), declarations: m[2] }));

const rulesOf = (selector: string) =>
  rules
    .filter((rule) => rule.selectors.split(',').some((s) => s.trim() === selector))
    .map(({ declarations }) => declarations)
    .join('\n');

const tokens = readFileSync(join(import.meta.dirname, 'tokens.css'), 'utf8');

/** A custom property's rem value, from the tokens or from a rule's declarations. */
const remOf = (source: string, name: string) => {
  const found = new RegExp(`${name}:\\s*([\\d.]+)rem`).exec(source);
  if (!found) throw new Error(`${name} is not given in rem`);
  return Number(found[1]);
};

/** A classic (non-overlay) vertical page scrollbar takes about 17 px of the viewport (review round 2, L-1). */
const SCROLLBAR_PX = 17;

const LITERAL_COLOUR = /#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i;

describe('Comparison styles (spec 0017, User experience, AC-7)', () => {
  const ownRules = rules.filter(({ selectors }) => /\.(comparison-|pipeline-compare)/.test(selectors));

  it('uses tokens only, never a literal colour', () => {
    expect(ownRules.length).toBeGreaterThanOrEqual(30);
    for (const { selectors, declarations } of ownRules) expect(declarations, selectors).not.toMatch(LITERAL_COLOUR);
  });

  it('scrolls the table sideways inside its own region and keeps the criterion column fixed at the left', () => {
    expect(rulesOf('.table-scroll')).toMatch(/overflow-x:\s*auto/);
    const sticky = rulesOf('.comparison-table th.comparison-criterion');
    expect(sticky).toMatch(/position:\s*sticky/);
    expect(sticky).toMatch(/left:\s*0/);
    expect(sticky).toMatch(/background:\s*var\(--color-surface\)/);
  });

  it('draws the notice as the Pipeline’s violet strip, and no column differently from another', () => {
    expect(rulesOf('.comparison-notice')).toMatch(/background:\s*var\(--color-tint\)/);
    expect(rulesOf('.comparison-notice')).toMatch(/color:\s*var\(--color-tint-text\)/);
    expect(css).not.toMatch(/\.comparison-[a-z-]*(best|top|winner|highlight|rank)/);
    expect(css).not.toMatch(/\.comparison-table\s+(td|th):(first-of-type|nth)/);
  });

  it('wraps long words inside a cell and a card, never pushing the page sideways', () => {
    expect(rulesOf('.comparison-cell')).toMatch(/overflow-wrap:\s*anywhere/);
    expect(rulesOf('.comparison-card-item')).toMatch(/overflow-wrap:\s*anywhere/);
    expect(rulesOf('.comparison-criterion-text')).toMatch(/overflow-wrap:\s*anywhere/);
  });

  // Fix round 1, M-1: the spec's Clarify ("At most four") says four candidate columns and the criterion column fit
  // 1024–1440 px side by side; at 768–1023 px four may scroll inside the region. The content area is the viewport less
  // the sidebar and the main area's padding on both sides, less the region's 1 px border on each side, less a classic
  // vertical page scrollbar (fix round 2, review round 2 L-1: a 6 px margin was not enough beside a 17 px scrollbar).
  describe('fits four candidates beside the criterion column from 1024 px (Clarify, "At most four"; fix round 1, M-1)', () => {
    const table = rulesOf('.comparison-table');
    const mainPadding = /padding:\s*var\((--[a-z0-9-]+)\)/.exec(rulesOf('.app-main'))?.[1] ?? '--missing';
    const contentAt = (viewportPx: number) => viewportPx / 16 - remOf(tokens, '--sidebar-width') - 2 * remOf(tokens, mainPadding) - 2 / 16 - SCROLLBAR_PX / 16;
    const columns = () => ({ criterion: remOf(table, '--comparison-criterion-width'), candidate: remOf(table, '--comparison-candidate-min') });

    it('takes its minimum width from the two column widths and the column count', () => {
      expect(table).toMatch(/min-width:\s*calc\(var\(--comparison-criterion-width\) \+ var\(--comparison-columns, 4\) \* var\(--comparison-candidate-min\)\)/);
      expect(rulesOf('.comparison-table th.comparison-criterion')).toMatch(/width:\s*var\(--comparison-criterion-width\)/);
    });

    it('needs no sideways scroll for four at 1024 px, even beside a 17 px page scrollbar, and scrolls inside its region at 768 px', () => {
      const { criterion, candidate } = columns();
      expect(criterion + 4 * candidate).toBeLessThanOrEqual(contentAt(1024));
      expect(criterion + 4 * candidate).toBeGreaterThan(contentAt(768));
    });

    it('leaves room in a candidate cell for the widest verdict pill (KARŞILAMIYOR, 114 px in Chrome)', () => {
      const inline = /padding:\s*var\(--space-\d\)\s+var\((--space-\d)\)/.exec(rulesOf('.comparison-table td'))?.[1];
      expect(inline).toBeDefined();
      expect(columns().candidate - 2 * remOf(tokens, inline ?? '--missing')).toBeGreaterThanOrEqual(114 / 16);
    });

    // Fix round 2: at 9.5rem the criterion column's own inline padding (space-3) left 128 px for the type badge, and
    // the Turkish OLMAZSA OLMAZ (132 px in Chrome) passed the cell's content box by 4 px; the column uses the cells'
    // space-2 instead.
    it('leaves room in the criterion column for the widest type badge (OLMAZSA OLMAZ, 132 px in Chrome)', () => {
      const criterionRule = rulesOf('.comparison-table th.comparison-criterion');
      const ownInline = /padding-inline:\s*var\((--space-\d)\)/.exec(criterionRule)?.[1];
      const cellInline = /padding:\s*var\(--space-\d\)\s+var\((--space-\d)\)/.exec(rulesOf('.comparison-table th'))?.[1];
      const inline = ownInline ?? cellInline;
      expect(inline).toBeDefined();
      const border = /border-right:\s*1px/.test(criterionRule) ? 1 / 16 : 0;
      expect(columns().criterion - 2 * remOf(tokens, inline ?? '--missing') - border).toBeGreaterThanOrEqual(132 / 16);
    });
  });
});
