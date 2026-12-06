import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

/** The pipeline section's rules (spec 0011), from its first selector to the end of the file. */
const pipeline = css.slice(css.indexOf('.archive-reason-badge'));

/** Every innermost rule (a selector list and its declarations); a rule inside an @-block is listed on its own too. */
const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => ({ selectors: m[1].trim(), declarations: m[2] }));

/** The declarations of every rule that lists this selector, alone or in a group, joined. */
const rulesOf = (selector: string) =>
  rules
    .filter((rule) => rule.selectors.split(',').some((s) => s.trim() === selector))
    .map(({ declarations }) => declarations)
    .join('\n');

describe('Pipeline and Application styles (spec 0011, Design reference, AC-10)', () => {
  it('keeps a rationale’s own line breaks and wraps long unbroken words inside the history', () => {
    expect(rulesOf('.history-rationale')).toMatch(/white-space:\s*pre-wrap/);
    expect(rulesOf('.history-rationale')).toMatch(/overflow-wrap:\s*anywhere/);
  });

  it('draws the archive reason and ARCHIVED in grey tokens, never a status colour', () => {
    const grey = rulesOf('.archived-badge');
    expect(grey).toMatch(/background:\s*var\(--color-border\)/);
    expect(grey).toMatch(/color:\s*var\(--color-text-muted-page\)/);
    expect(grey).not.toMatch(/--color-(success|warning|danger|violet)/);
  });

  it('uses tokens only, never a literal colour', () => {
    expect(pipeline).not.toMatch(/#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i);
  });

  it('lays the board and the Application screen out by their own width (container queries named as their containers)', () => {
    expect(rulesOf('.pipeline-page')).toMatch(/container:\s*pipeline-page\s*\/\s*inline-size/);
    expect(rulesOf('.application-page')).toMatch(/container:\s*application-page\s*\/\s*inline-size/);
    expect(pipeline).toMatch(/@container pipeline-page \(width < 56rem\)\s*\{\s*\.pipeline-columns\s*\{\s*grid-template-columns:\s*repeat\(2,/);
    expect(pipeline).toMatch(/@container pipeline-page \(width < 30rem\)\s*\{\s*\.pipeline-columns\s*\{\s*grid-template-columns:\s*minmax\(0, 1fr\)/);
    expect(pipeline).toMatch(/@container application-page \(width < 48rem\)\s*\{\s*\.application-layout\s*\{\s*grid-template-columns:\s*minmax\(0, 1fr\)/);
    expect(pipeline).not.toMatch(/@container (?!pipeline-page|application-page|applications-card)/);
  });

  it('lays Move several out in the column head beside the count, wrapping under the title in a narrow column (spec 0020, VERIFY round 1, F-2)', () => {
    const head = rulesOf('.pipeline-column-head');
    expect(head).toMatch(/display:\s*flex/);
    expect(head).toMatch(/flex-wrap:\s*wrap/);
    expect(head).toMatch(/align-items:\s*center/);
    expect(head).toMatch(/min-width:\s*0/);
    expect(rulesOf('.pipeline-column-head .pipeline-column-title')).toMatch(/flex:\s*1 1 auto/);
    expect(rulesOf('.pipeline-column-head .pipeline-column-title')).toMatch(/min-width:\s*0/);
    expect(rulesOf('.pipeline-move-several')).toMatch(/flex:\s*0 0 auto/);
    // No rule sends the button back to a row of its own.
    expect(rulesOf('.pipeline-move-several')).not.toMatch(/align-self|width:\s*100%/);
  });

  it('keeps a business id in a dialog title on one line (VERIFY round 1, L-1)', () => {
    expect(rulesOf('.unbroken')).toMatch(/white-space:\s*nowrap/);
  });

  it('draws the stage pill on the Application heading upper case, as brief Screen 1, never wrapped (VERIFY round 1, Info-3)', () => {
    const pill = rulesOf('.application-badges .stage-badge');
    expect(pill).toMatch(/text-transform:\s*uppercase/);
    expect(pill).toMatch(/white-space:\s*nowrap/);
    expect(pill).not.toMatch(/#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i);
  });

  it('lays every Assessment information row out label left, value right, at every width (VERIFY round 1, Info-4)', () => {
    const row = rulesOf('.application-info .profile-item');
    expect(row).toMatch(/flex-wrap:\s*nowrap/);
    expect(rulesOf('.application-info dt')).toMatch(/flex:\s*0 1 auto/);
    expect(rulesOf('.application-info dt')).toMatch(/min-width:\s*min-content/);
    expect(rulesOf('.application-info dd')).toMatch(/flex:\s*1 1 0/);
    expect(rulesOf('.application-info dd')).toMatch(/text-align:\s*end/);
    // No container or media rule puts the rows back to wrapping.
    expect(pipeline).not.toMatch(/\.application-info \.profile-item\s*\{[^}]*flex-wrap:\s*wrap/);
  });

  it('lets the export’s separator labels wrap inside the dialog, and only them (spec 0021, VERIFY round 1, F-1)', () => {
    const option = rulesOf('.export-form .choice-field .radio-option');
    expect(option).toMatch(/white-space:\s*normal/);
    expect(option).toMatch(/align-items:\s*flex-start/);
    expect(rulesOf('.export-form .choice-field .radio-option input')).toMatch(/flex-shrink:\s*0/);
    // The short options of the other dialogs (reasons, verdicts, consent) keep their one line.
    expect(rulesOf('.choice-field .radio-option')).toMatch(/white-space:\s*nowrap/);
    expect(rulesOf('.choice-field .radio-option')).not.toMatch(/white-space:\s*normal/);
    expect(rulesOf('.radio-option')).not.toMatch(/white-space:\s*normal/);
  });
});
