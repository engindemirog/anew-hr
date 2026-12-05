import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

/** The CV card's rules (spec 0015), from its first selector to the end of the file. */
const cv = css.slice(css.indexOf('.cv-note'));

const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => ({ selectors: m[1].trim(), declarations: m[2] }));
const rulesOf = (selector: string) =>
  rules
    .filter((rule) => rule.selectors.split(',').some((s) => s.trim() === selector))
    .map(({ declarations }) => declarations)
    .join('\n');

describe('CV card styles (spec 0015, Design reference, AC-5, AC-10)', () => {
  it('keeps the masked text’s own line breaks and wraps long unbroken words (links, markers) inside the card', () => {
    expect(rulesOf('.cv-evidence-text')).toMatch(/white-space:\s*pre-wrap/);
    expect(rulesOf('.cv-evidence-text')).toMatch(/overflow-wrap:\s*anywhere/);
  });

  it('draws Text read in the success tokens and No text found in the warning tokens', () => {
    expect(rulesOf('.cv-text-TextRead')).toMatch(/background:\s*var\(--color-success-bg\)/);
    expect(rulesOf('.cv-text-TextRead')).toMatch(/color:\s*var\(--color-success-text\)/);
    expect(rulesOf('.cv-text-NoTextFound')).toMatch(/background:\s*var\(--color-warning-bg\)/);
    expect(rulesOf('.cv-text-NoTextFound')).toMatch(/color:\s*var\(--color-warning-text\)/);
  });

  it('hides the collapsed text region and uses tokens only, never a literal colour', () => {
    expect(rulesOf('.cv-evidence[hidden]')).toMatch(/display:\s*none/);
    expect(cv).not.toMatch(/#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i);
  });

  it('makes the masked-text toggle as tall as the card’s buttons: their padding and a 1 px border (VERIFY F5)', () => {
    expect(rulesOf('button')).toMatch(/padding:\s*var\(--space-2\) var\(--space-4\)/);
    expect(rulesOf('button')).toMatch(/border:\s*1px solid/);
    expect(rulesOf('.cv-disclosure')).toMatch(/padding-block:\s*var\(--space-2\)/);
    expect(rulesOf('.cv-disclosure')).toMatch(/border:\s*1px solid transparent/);
  });

  it('gives the CV card the whole row of the record’s cards and scrolls a long masked text inside it (VERIFY F6)', () => {
    expect(rulesOf('.candidate-cards > .cv-card')).toMatch(/grid-column:\s*1 \/ -1/);
    expect(rulesOf('.cv-evidence')).toMatch(/max-height:\s*40rem/);
    expect(rulesOf('.cv-evidence')).toMatch(/overflow-y:\s*auto/);
  });
});
