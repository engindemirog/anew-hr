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
});
