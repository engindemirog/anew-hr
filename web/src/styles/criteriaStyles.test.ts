import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

/** Every rule as its selector list and its declarations (a rule opening a media block keeps its own selector). */
const rules = css
  .split('}')
  .map((block) => block.split('{'))
  .filter((parts) => parts.length >= 2)
  .map((parts) => parts.slice(-2))
  .map(([selectors, declarations]) => ({ selectors: selectors.trim(), declarations }));

/** The declarations of every rule that lists this selector, alone or in a group, joined. */
const rulesOf = (selector: string) =>
  rules
    .filter(({ selectors }) => selectors.split(',').some((s) => s.trim() === selector))
    .map(({ declarations }) => declarations)
    .join('\n');

describe('Criterion type badges and notes (spec 0009, AC-9; VERIFY round 1, L-1)', () => {
  const badgeRules = rules.filter(({ selectors }) => /\.criterion-type-(badge|Required|Preferred)\b/.test(selectors));

  it('draws the type badges in neutral tokens only, never the green, amber or red of a verdict or status', () => {
    expect(badgeRules.length).toBeGreaterThanOrEqual(3);
    for (const { selectors, declarations } of badgeRules) {
      expect(declarations, selectors).not.toMatch(/--color-(success|warning|danger|error)/);
      // Colours come from tokens, never a literal value that could be any colour.
      expect(declarations, selectors).not.toMatch(/#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i);
    }
    expect(rulesOf('.criterion-type-badge')).toMatch(/color:\s*var\(--color-text-muted-page\)/);
    expect(rulesOf('.criterion-type-Required')).toMatch(/background:\s*var\(--color-border\)/);
    expect(rulesOf('.criterion-type-Preferred')).toMatch(/background:\s*var\(--color-surface\)/);
  });

  it('keeps the note’s own line breaks and wraps long unbroken notes inside their column', () => {
    expect(rulesOf('.criterion-note')).toMatch(/white-space:\s*pre-wrap/);
    expect(rulesOf('.criterion-note')).toMatch(/overflow-wrap:\s*anywhere/);
  });
});
