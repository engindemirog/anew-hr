import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => ({ selectors: m[1].trim(), declarations: m[2] }));

const LITERAL_COLOUR = /#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i;

describe('Candidate summary styles (spec 0019, User experience)', () => {
  const ownRules = rules.filter(({ selectors }) => /\.summary-/.test(selectors));

  it('uses tokens only, never a literal colour', () => {
    expect(ownRules.length).toBeGreaterThanOrEqual(20);
    for (const { selectors, declarations } of ownRules) expect(declarations, selectors).not.toMatch(LITERAL_COLOUR);
  });

  it('stacks a block below 1024 px and lays it out in two columns from 1024 px', () => {
    const base = ownRules.find(({ selectors }) => selectors === '.summary-block')!;
    expect(base.declarations).toMatch(/grid-template-columns:\s*minmax\(0, 1fr\);/);
    expect(css).toMatch(/@media \(min-width: 1024px\)\s*\{\s*\.summary-block\s*\{\s*grid-template-columns:\s*minmax\(0, 2fr\) minmax\(0, 3fr\);/);
  });

  it('draws Still open and Findings differ alike, in neutral colours, never ranked or highlighted', () => {
    expect(ownRules.some(({ selectors }) => /summary-flag-(open|differ)/.test(selectors))).toBe(false);
    expect(css).not.toMatch(/\.summary-[a-z-]*(best|top|winner|highlight|rank|score)/);
    expect(ownRules.find(({ selectors }) => selectors === '.summary-flag')!.declarations).not.toMatch(/--color-(success|warning|danger|error)/);
  });

  it('insets the Interviews card’s lines and its empty line like every other card’s content (VERIFY round 1, F-1)', () => {
    const names = (selectors: string) => selectors.split(',').map((s) => s.trim());
    const at = (selector: string) => rules.findIndex(({ selectors }) => names(selectors).includes(selector));
    for (const selector of ['.summary-interview-list', '.summary-interview-empty']) {
      const rule = ownRules.find(({ selectors }) => names(selectors).includes(selector));
      expect(rule?.declarations, selector).toMatch(/padding:\s*var\(--space-3\) var\(--space-5\) var\(--space-4\);/);
    }
    // After spec 0018's rules it reuses (their padding: 0 / margin: 0), so the inset wins at equal specificity.
    expect(at('.summary-interview-list')).toBeGreaterThan(at('.kit-scorecard-list'));
    expect(at('.summary-interview-empty')).toBeGreaterThan(at('.kit-scorecards-empty'));
  });

  it('wraps long words in a block, never pushing the page sideways', () => {
    expect(ownRules.find(({ selectors }) => selectors === '.summary-block')!.declarations).toMatch(/overflow-wrap:\s*anywhere/);
    expect(ownRules.find(({ selectors }) => selectors === '.summary-finding-note')!.declarations).toMatch(/overflow-wrap:\s*anywhere/);
  });
});
