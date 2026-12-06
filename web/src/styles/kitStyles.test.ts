import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { PAIRS } from './contrast';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

/** Every innermost rule (a selector list and its declarations); a rule inside an @-block is listed on its own too. */
const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => ({ selectors: m[1].trim(), declarations: m[2] }));

const rulesOf = (selector: string) =>
  rules
    .filter((rule) => rule.selectors.split(',').some((s) => s.trim() === selector))
    .map(({ declarations }) => declarations)
    .join('\n');

const LITERAL_COLOUR = /#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i;

describe('Interview kit and scorecard styles (spec 0018, User experience, AC-10)', () => {
  const ownRules = rules.filter(({ selectors }) => /\.(kit-|finding-badge|scorecard-|question-|match-kit-link)/.test(selectors));

  it('uses tokens only, never a literal colour', () => {
    expect(ownRules.length).toBeGreaterThanOrEqual(30);
    for (const { selectors, declarations } of ownRules) expect(declarations, selectors).not.toMatch(LITERAL_COLOUR);
  });

  it('draws the findings as the verdict badges: Met green, Not met red, Still unclear amber, Not covered grey, upper case', () => {
    expect(rulesOf('.finding-badge')).toMatch(/text-transform:\s*uppercase/);
    expect(rulesOf('.finding-badge')).toMatch(/white-space:\s*nowrap/);
    expect(rulesOf('.finding-badge-Met')).toMatch(/background:\s*var\(--color-success-bg\)[\s\S]*color:\s*var\(--color-success-text\)/);
    expect(rulesOf('.finding-badge-NotMet')).toMatch(/background:\s*var\(--color-danger-bg\)[\s\S]*color:\s*var\(--color-danger-text\)/);
    expect(rulesOf('.finding-badge-StillUnclear')).toMatch(/background:\s*var\(--color-warning-bg\)[\s\S]*color:\s*var\(--color-warning-text\)/);
    expect(rulesOf('.finding-badge-NotCovered')).toMatch(/background:\s*var\(--color-border\)[\s\S]*color:\s*var\(--color-text-muted-page\)/);
  });

  it('draws every text colour it uses on a background whose contrast is checked', () => {
    const checked = new Set(PAIRS.map((pair) => `${pair.text} on ${pair.background}`));
    expect(checked).toContain('--color-text-muted-page on --color-border');
    expect(checked).toContain('--color-accent on --color-surface');
    expect(checked).toContain('--color-tint-text on --color-tint');
  });

  it('draws no second divider when the first group sits right under the header (VERIFY r1 Info-5)', () => {
    expect(rulesOf('.kit-group')).toMatch(/border-top:\s*1px solid/);
    expect(rulesOf('.kit-card-header + .kit-group')).toMatch(/border-top:\s*0/);
    expect(rulesOf('.kit-card-header + .kit-group')).toMatch(/margin-top:\s*0/);
  });

  it('draws the notice strip violet, as the matrix’s', () => {
    expect(rulesOf('.kit-notice')).toMatch(/background:\s*var\(--color-tint\)/);
    expect(rulesOf('.kit-notice')).toMatch(/color:\s*var\(--color-tint-text\)/);
  });

  it('keeps engine and person text wrapping inside its column', () => {
    for (const selector of ['.kit-question-text', '.kit-listen', '.kit-origin', '.scorecard-note', '.kit-scorecard-list']) {
      expect(rulesOf(selector), selector).toMatch(/overflow-wrap:\s*anywhere/);
    }
    expect(rulesOf('.scorecard-note')).toMatch(/white-space:\s*pre-wrap/);
  });

  it('uses the matrix’s two columns and stacks groups and blocks on a narrow card (container queries named as their containers)', () => {
    expect(rulesOf('.kit-card')).toMatch(/container:\s*kit-card\s*\/\s*inline-size/);
    expect(rulesOf('.scorecard-card')).toMatch(/container:\s*scorecard-card\s*\/\s*inline-size/);
    expect(rulesOf('.kit-group')).toMatch(/grid-template-columns:\s*minmax\(0, 2fr\) minmax\(0, 3fr\)/);
    expect(rulesOf('.scorecard-body')).toMatch(/grid-template-columns:\s*minmax\(0, 2fr\) minmax\(0, 3fr\)/);
    expect(css).toMatch(/@container kit-card \(width < 36rem\)\s*\{\s*\.kit-group\s*\{\s*grid-template-columns:\s*minmax\(0, 1fr\)/);
    expect(css).toMatch(/@container scorecard-card \(width < 36rem\)\s*\{\s*\.scorecard-body\s*\{\s*grid-template-columns:\s*minmax\(0, 1fr\)/);
  });

  it('keeps an unavailable suggest button looking unavailable and a busy row showing progress', () => {
    expect(rulesOf('.kit-item[aria-busy=\'true\']')).toMatch(/cursor:\s*progress/);
    expect(rulesOf(".kit-actions > button[aria-disabled='true']")).toMatch(/cursor:\s*progress/);
  });
});
