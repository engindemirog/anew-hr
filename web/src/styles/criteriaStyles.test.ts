import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

type Rule = { selectors: string; declarations: string; media?: string };

/** The Criteria card's own size query, by its exact container name: another name would never apply (VERIFY round 3, L-4). */
const CARD_QUERY = /^@container criteria-card \(/;

/** Every rule as its selector list and its declarations, with the media block it sits in, if any. */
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

/** The declarations of every rule outside a media block that lists this selector, alone or in a group, joined. */
const rulesOf = (selector: string) =>
  rules
    .filter((rule) => rule.media === undefined && rule.selectors.split(',').some((s) => s.trim() === selector))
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

describe('Criterion row actions (spec 0009, AC-9; VERIFY round 1, L-2)', () => {
  const card = readFileSync(join(import.meta.dirname, '..', 'pages', 'CriteriaCard.tsx'), 'utf8');

  it('keeps a fixed slot for Move up and Move down, so the actions take one width on every row and the notes align', () => {
    expect(rulesOf('.criterion-actions')).toMatch(/display:\s*grid/);
    expect(rulesOf('.criterion-actions')).toMatch(/grid-template-columns:\s*repeat\(2,\s*\d+(\.\d+)?rem\)\s+auto\s+auto;/);
    expect(rulesOf(".criterion-actions > [data-move='up']")).toMatch(/grid-column:\s*1;/);
    expect(rulesOf(".criterion-actions > [data-move='down']")).toMatch(/grid-column:\s*2;/);
    expect(rulesOf('.criterion-actions > .criterion-edit')).toMatch(/grid-column:\s*3;/);
    expect(rulesOf('.criterion-actions > .criterion-remove')).toMatch(/grid-column:\s*4;/);
    expect(card).toContain('className="button-secondary criterion-edit"');
    expect(card).toContain('className="button-danger criterion-remove"');
  });

  it('packs the actions to the start, with no empty slot, once the row is one column on a narrow screen', () => {
    // The narrow card is a container query since VERIFY round 2, M-2.
    const narrow = rules.find((rule) => CARD_QUERY.test(rule.media ?? '') && rule.selectors === '.criterion-actions');
    expect(narrow?.declarations).toMatch(/display:\s*flex/);
  });
});

describe('Criteria card heading divider (spec 0009, AC-9; VERIFY round 1, Info-4)', () => {
  it('draws one line under the heading: a list right below it has no gap and its first row no top border', () => {
    expect(rulesOf('.criteria-card-header')).toMatch(/border-bottom:\s*1px solid/);
    expect(rulesOf('.criteria-status + .criteria-list')).toMatch(/margin-top:\s*0;/);
    expect(rulesOf('.criteria-status + .criteria-list > .criterion-row:first-child')).toMatch(/border-top:\s*0;/);
  });
});

describe('Criterion type options (spec 0009, AC-9; VERIFY round 1, Info-5)', () => {
  it('never breaks an option inside its label, so “Olmazsa olmaz” and “Olsa iyi olur” stay on one line at 360 px', () => {
    expect(rulesOf('.criterion-type-field .radio-option')).toMatch(/white-space:\s*nowrap/);
    expect(rulesOf('.radio-row')).toMatch(/flex-wrap:\s*wrap/);
  });
});

describe('Criterion rows on a narrow card (spec 0009, AC-9; VERIFY round 2, M-2)', () => {
  const card = readFileSync(join(import.meta.dirname, '..', 'pages', 'CriteriaCard.tsx'), 'utf8');
  const inCardQuery = (selector: string) => rules.find((rule) => rule.selectors === selector && CARD_QUERY.test(rule.media ?? ''));

  it('stacks the row — text and badge, then the note, then the actions — whenever the card is narrower than at a 1024 px viewport, by the card’s own width', () => {
    expect(rulesOf('.criteria-card')).toMatch(/container:\s*criteria-card\s*\/\s*inline-size;/);
    // 44.875rem = 718 px, the card's content width at a 1024 px viewport: 1023 px stacks, 1024 px keeps the columns.
    expect(inCardQuery('.criterion-row')?.media).toMatch(/\(width < 44\.875rem\)/);
    expect(inCardQuery('.criterion-row')?.declarations).toMatch(/grid-template-columns:\s*minmax\(0,\s*1fr\);/);
    expect(inCardQuery('.criterion-actions')?.declarations).toMatch(/display:\s*flex/);
    // One column draws them in source order: text and badge, note, actions.
    expect(card.indexOf('className="criterion-main"')).toBeLessThan(card.indexOf('className="criterion-note"'));
    expect(card.indexOf('className="criterion-note"')).toBeLessThan(card.indexOf('className="criterion-actions"'));
    // No viewport breakpoint decides the row any more.
    expect(rules.filter((rule) => rule.media?.startsWith('@media') && /\.criterion-(row|actions)\b/.test(rule.selectors))).toEqual([]);
  });
});

describe('Criterion row buttons (spec 0009, AC-9; VERIFY round 2, L-3)', () => {
  it('are as tall as 0008’s buttons: the same vertical padding as every button, narrower only at the sides', () => {
    expect(rulesOf('button')).toMatch(/padding:\s*var\(--space-2\)\s+var\(--space-4\);/);
    expect(rulesOf('.criterion-actions > button')).toMatch(/padding:\s*var\(--space-2\)\s+var\(--space-3\);/);
  });
});
