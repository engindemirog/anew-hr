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
});
