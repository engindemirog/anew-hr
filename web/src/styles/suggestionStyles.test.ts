import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

type Rule = { selectors: string; declarations: string; media?: string };

/** The suggestions card's own size query, by its exact container name: another name would never apply. */
const CARD_QUERY = /^@container suggestions-card \(width < 44\.875rem\)/;

/** Every rule as its selector list and its declarations, with the media block it sits in, if any (as criteriaStyles.test.ts). */
const rules: Rule[] = [];
{
  let text = '';
  let selectors: string | undefined;
  let media: string | undefined;
  for (const char of css) {
    if (char === '{') {
      if (text.trim().startsWith('@')) media = text.trim();
      else selectors = text.trim();
      text = '';
    } else if (char === '}') {
      if (selectors !== undefined) rules.push({ selectors, declarations: text, media });
      else media = undefined;
      selectors = undefined;
      text = '';
    } else {
      text += char;
    }
  }
}

const rulesOf = (selector: string) =>
  rules
    .filter((rule) => rule.media === undefined && rule.selectors.split(',').some((s) => s.trim() === selector))
    .map(({ declarations }) => declarations)
    .join('\n');

const LITERAL_COLOUR = /#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i;

describe('Engine suggestions card styles (spec 0014, User experience, AC-10)', () => {
  const ownRules = rules.filter(({ selectors }) => /\.(suggestion|suggestions|engine-suggestion|criteria-suggest|criterion-origin|criteria-card-actions)\b/.test(selectors));

  it('uses tokens only, never a literal colour, nor the green, amber or red of a verdict', () => {
    expect(ownRules.length).toBeGreaterThanOrEqual(10);
    for (const { selectors, declarations } of ownRules) {
      expect(declarations, selectors).not.toMatch(LITERAL_COLOUR);
      expect(declarations, selectors).not.toMatch(/--color-(success|warning|danger|error)/);
    }
  });

  it('draws the ENGINE SUGGESTION pill in the violet tokens', () => {
    expect(rulesOf('.engine-suggestion-pill')).toMatch(/background:\s*var\(--color-violet-bg\)/);
    expect(rulesOf('.engine-suggestion-pill')).toMatch(/color:\s*var\(--color-violet-text\)/);
    expect(rulesOf('.engine-suggestion-pill')).toMatch(/text-transform:\s*uppercase/);
  });

  it('draws the notice strip at the foot in the tint tokens', () => {
    expect(rulesOf('.suggestions-notice')).toMatch(/background:\s*var\(--color-tint\)/);
    expect(rulesOf('.suggestions-notice')).toMatch(/color:\s*var\(--color-tint-text\)/);
  });

  it('lays a row out as the criteria rows: text left, note right, the passage below, wrapping long engine text', () => {
    expect(rulesOf('.suggestions-card')).toMatch(/container:\s*suggestions-card\s*\/\s*inline-size/);
    expect(rulesOf('.suggestion-row')).toMatch(/grid-template-columns:\s*minmax\(0,\s*2fr\)\s+minmax\(0,\s*3fr\)/);
    expect(rulesOf('.suggestion-passage')).toMatch(/grid-column:\s*1\s*\/\s*-1/);
    expect(rulesOf('.suggestion-passage')).toMatch(/color:\s*var\(--color-text-muted\)/);
    expect(rulesOf('.suggestion-passage')).toMatch(/overflow-wrap:\s*anywhere/);
    expect(rulesOf('.suggestion-main')).toMatch(/overflow-wrap:\s*anywhere/);
  });

  it('stacks a row in one column on a narrow card, by the card’s own width', () => {
    const narrow = rules.find((rule) => CARD_QUERY.test(rule.media ?? '') && rule.selectors === '.suggestion-row');
    expect(narrow?.declarations).toMatch(/grid-template-columns:\s*minmax\(0,\s*1fr\)/);
  });

  it('lets Suggest from posting and Add criterion wrap together', () => {
    expect(rulesOf('.criteria-card-actions')).toMatch(/flex-wrap:\s*wrap/);
  });
});
