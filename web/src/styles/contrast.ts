/**
 * WCAG 2.x contrast (spec 0003, AC-7). PAIRS lists every text colour token app.css uses, with each
 * background it is drawn on; contrast.test.ts checks them against tokens.css.
 */
export interface ColourPair {
  text: string;
  background: string;
  /** Large text (≥ 18.66 px bold or ≥ 24 px) needs 3:1 instead of 4.5:1. */
  large?: boolean;
}

export const PAIRS: ColourPair[] = [
  { text: '--color-text', background: '--color-surface' },
  { text: '--color-text', background: '--color-page' },
  { text: '--color-text-muted', background: '--color-surface' },
  { text: '--color-text-muted-page', background: '--color-page' },
  { text: '--color-text-muted-page', background: '--color-surface' },
  { text: '--color-text-muted-page', background: '--color-border' },
  { text: '--color-nav-text', background: '--color-sidebar' },
  { text: '--color-nav-text', background: '--color-sidebar-divider' },
  { text: '--color-sidebar-muted', background: '--color-sidebar' },
  { text: '--color-mark-text', background: '--color-sidebar' },
  { text: '--color-mark-accent', background: '--color-sidebar' },
  { text: '--color-on-accent', background: '--color-accent' },
  { text: '--color-on-accent', background: '--color-accent-hover' },
  { text: '--color-accent', background: '--color-surface' },
  { text: '--color-accent', background: '--color-tint' },
  { text: '--color-tint-text', background: '--color-tint' },
  { text: '--color-success-text', background: '--color-success-bg' },
  { text: '--color-warning-text', background: '--color-warning-bg' },
  { text: '--color-danger-text', background: '--color-danger-bg' },
  { text: '--color-danger-text', background: '--color-surface' },
  { text: '--color-violet-text', background: '--color-violet-bg' },
  // Spec 0010: the masked card's id on the card surface.
  { text: '--color-violet-text', background: '--color-surface' },
  // Spec 0005: the confirm button of a deactivation.
  { text: '--color-surface', background: '--color-danger-text' },
];

/**
 * Focus ring colours against what they meet (non-text, 3:1, WCAG 1.4.11). The ring is two bands:
 * accent and white. On light surfaces the white band sits against the surface and the accent band
 * against the page or surface. In the sidebar the ring is inset, with an accent edge and a white
 * band inside. The accent is only about 2.5:1 on navy, so the white band carries visibility there
 * and on the accent current item.
 */
export const FOCUS_RING_PAIRS: Array<{ ring: string; background: string }> = [
  { ring: '--color-accent', background: '--color-surface' },
  { ring: '--color-accent', background: '--color-page' },
  { ring: '--color-surface', background: '--color-sidebar' },
  { ring: '--color-surface', background: '--color-accent' },
];

/** Reads the `--name: #rrggbb;` declarations of a stylesheet. */
export function parseTokens(css: string): Record<string, string> {
  return Object.fromEntries([...css.matchAll(/(--[\w-]+):\s*(#[0-9a-fA-F]{6})\s*;/g)].map((m) => [m[1], m[2].toLowerCase()]));
}

function luminance(hex: string): number {
  const channel = (offset: number) => {
    const value = parseInt(hex.slice(offset, offset + 2), 16) / 255;
    return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
  };
  return 0.2126 * channel(1) + 0.7152 * channel(3) + 0.0722 * channel(5);
}

export function contrastRatio(foreground: string, background: string): number {
  const [lighter, darker] = [luminance(foreground), luminance(background)].sort((a, b) => b - a);
  return (lighter + 0.05) / (darker + 0.05);
}
