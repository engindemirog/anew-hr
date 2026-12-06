import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

/** Every innermost rule (a selector list and its declarations); a rule inside an @-block is listed on its own too. */
const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => ({ selectors: m[1].trim(), declarations: m[2] }));

const rulesOf = (selector: string) =>
  rules
    .filter((rule) => rule.selectors.split(',').some((s) => s.trim() === selector))
    .map(({ declarations }) => declarations)
    .join('\n');

const LITERAL_COLOUR = /#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i;

describe('Criteria match styles (spec 0016, User experience, AC-10)', () => {
  const ownRules = rules.filter(({ selectors }) => /\.(match-|verdict-pill|human-verdict|application-main)/.test(selectors));

  it('uses tokens only, never a literal colour', () => {
    expect(ownRules.length).toBeGreaterThanOrEqual(20);
    for (const { selectors, declarations } of ownRules) expect(declarations, selectors).not.toMatch(LITERAL_COLOUR);
  });

  it('draws the verdict pills by meaning: Met green, Uncertain amber, Not met red, upper case, the word always shown', () => {
    expect(rulesOf('.verdict-pill')).toMatch(/text-transform:\s*uppercase/);
    expect(rulesOf('.verdict-pill-Met')).toMatch(/background:\s*var\(--color-success-bg\)[\s\S]*color:\s*var\(--color-success-text\)/);
    expect(rulesOf('.verdict-pill-Uncertain')).toMatch(/background:\s*var\(--color-warning-bg\)[\s\S]*color:\s*var\(--color-warning-text\)/);
    expect(rulesOf('.verdict-pill-NotMet')).toMatch(/background:\s*var\(--color-danger-bg\)[\s\S]*color:\s*var\(--color-danger-text\)/);
  });

  it('draws Screen 1’s head: the large violet figure on the light violet band', () => {
    expect(rulesOf('.match-summary')).toMatch(/background:\s*var\(--color-tint\)/);
    expect(rulesOf('.match-score-figure')).toMatch(/color:\s*var\(--color-accent\)/);
    expect(rulesOf('.match-score-figure')).toMatch(/font-size:\s*var\(--text-2xl\)/);
    expect(rulesOf('.match-notice')).toMatch(/background:\s*var\(--color-tint\)/);
  });

  it('keeps a passage italic, as written, and wrapping inside its column', () => {
    expect(rulesOf('.match-passage')).toMatch(/font-style:\s*italic/);
    expect(rulesOf('.match-passage')).toMatch(/white-space:\s*pre-wrap/);
    expect(rulesOf('.match-passage')).toMatch(/overflow-wrap:\s*anywhere/);
    expect(rulesOf('.match-criterion-text')).toMatch(/overflow-wrap:\s*anywhere/);
  });

  it('makes an unavailable Assess button look unavailable, as Suggest from posting and Add criterion do, but not while it runs (VERIFY F1)', () => {
    const unavailable = rulesOf(".match-ask > button[aria-disabled='true']:not([aria-busy='true'])");
    expect(unavailable).toMatch(/border-color:\s*var\(--color-border\)/);
    expect(unavailable).toMatch(/background:\s*var\(--color-border\)/);
    expect(unavailable).toMatch(/color:\s*var\(--color-text-muted-page\)/);
    expect(unavailable).toMatch(/cursor:\s*not-allowed/);
    expect(rulesOf(".match-ask > button[aria-busy='true']")).toMatch(/cursor:\s*progress/);
  });

  it('uses Screen 1’s two columns and stacks a row on a narrow card (container query named as its container)', () => {
    expect(rulesOf('.match-card')).toMatch(/container:\s*match-card\s*\/\s*inline-size/);
    expect(rulesOf('.match-row')).toMatch(/grid-template-columns:\s*minmax\(0, 2fr\) minmax\(0, 3fr\)/);
    expect(css).toMatch(/@container match-card \(width < 36rem\)\s*\{\s*\.match-row\s*\{\s*grid-template-columns:\s*minmax\(0, 1fr\)/);
  });
});
