import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { contrastRatio, FOCUS_RING_PAIRS, PAIRS, parseTokens } from './contrast';

const read = (name: string) => readFileSync(join(import.meta.dirname, name), 'utf8');
const tokens = parseTokens(read('tokens.css'));

describe('colour contrast (spec 0003, AC-7)', () => {
  it('computes the WCAG ratio', () => {
    expect(contrastRatio('#000000', '#ffffff')).toBeCloseTo(21, 1);
    expect(contrastRatio('#ffffff', '#ffffff')).toBeCloseTo(1, 5);
    expect(contrastRatio('#64748b', '#ffffff')).toBeCloseTo(4.76, 2);
  });

  it.each(PAIRS)('$text on $background meets AA', ({ text, background, large }) => {
    expect(tokens[text], `${text} is declared in tokens.css`).toBeDefined();
    expect(tokens[background], `${background} is declared in tokens.css`).toBeDefined();
    expect(contrastRatio(tokens[text], tokens[background])).toBeGreaterThanOrEqual(large ? 3 : 4.5);
  });

  it('declares a pair for every text colour token the stylesheet uses', () => {
    const used = new Set([...read('app.css').matchAll(/(?<![-\w])color:\s*var\((--[\w-]+)\)/g)].map((m) => m[1]));
    const declared = new Set(PAIRS.map((pair) => pair.text));
    expect([...used].filter((token) => !declared.has(token))).toEqual([]);
    expect(used.size).toBeGreaterThan(0);
  });

  it('uses no literal colour in app.css: every colour is a token', () => {
    // Allowed values are var(--…), transparent, currentColor, inherit and non-colour keywords.
    const colourProperty = /^\s*(color|background[\w-]*|border[\w-]*|outline[\w-]*|box-shadow)\s*:\s*([^;]+);/gm;
    const literal = /#[0-9a-fA-F]{3,8}\b|\b(?:rgba?|hsla?)\(|\b(?:white|black|red|green|blue|gray|grey)\b/;
    const offending = [...read('app.css').matchAll(colourProperty)]
      .filter(([, , value]) => literal.test(value))
      .map(([declaration]) => declaration.trim());
    expect(offending).toEqual([]);
  });

  it.each(FOCUS_RING_PAIRS)('focus ring $ring on $background shows (3:1, WCAG 1.4.11)', ({ ring, background }) => {
    expect(tokens[ring], `${ring} is declared in tokens.css`).toBeDefined();
    expect(tokens[background], `${background} is declared in tokens.css`).toBeDefined();
    expect(contrastRatio(tokens[ring], tokens[background])).toBeGreaterThanOrEqual(3);
  });

  it('draws the sidebar focus ring inside the link, so the sidebar edge never clips it', () => {
    const rule = /\.app-nav a:focus-visible\s*\{([^}]*)\}/.exec(read('app.css'));
    expect(rule, 'app.css has a .app-nav a:focus-visible rule').not.toBeNull();
    // Outer accent ring on the navy sidebar, inner white ring that also shows on the accent item.
    expect(rule![1]).toMatch(/box-shadow:\s*inset 0 0 0 2px var\(--color-accent\),\s*inset 0 0 0 4px var\(--color-surface\)/);
  });

  it('shows a disabled primary button as unavailable, unless it is busy (B-28)', () => {
    const rule = /\.button-primary:disabled:not\(\[aria-busy='true'\]\)\s*\{([^}]*)\}/.exec(read('app.css'));
    expect(rule, "app.css has a .button-primary:disabled:not([aria-busy='true']) rule").not.toBeNull();
    expect(rule![1]).toMatch(/background:\s*var\(--color-border\)/);
    expect(rule![1]).toMatch(/color:\s*var\(--color-text-muted-page\)/);
    expect(rule![1]).toMatch(/cursor:\s*not-allowed/);
  });

  it('keeps the auth card unpadded by main on narrow screens too (B-26)', () => {
    // A later same-specificity `.app-main` rule in the narrow media block would otherwise win.
    expect(read('app.css')).toMatch(/\.app-main\.auth-main\s*\{\s*padding:\s*0;\s*\}/);
  });

  it('keeps the reference values of the brief mockups', () => {
    expect(tokens['--color-sidebar']).toBe('#0f172a');
    expect(tokens['--color-accent']).toBe('#7c3aed');
    expect(tokens['--color-page']).toBe('#f1f5f9');
    expect(tokens['--color-mark-accent']).toBe('#c4b5fd');
  });
});
