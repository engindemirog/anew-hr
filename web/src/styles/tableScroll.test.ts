import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8');

/** The declarations of the rule whose selector is exactly this one, at the start of a line. */
const rule = (selector: string) => {
  const start = css.indexOf(`\n${selector} {`);
  return start < 0 ? '' : css.slice(start, css.indexOf('}', start));
};

describe('Users table at narrow widths (spec 0005, VERIFY round 1, M-1)', () => {
  it('scrolls sideways inside its card, whose corners still clip', () => {
    expect(rule('.table-scroll')).toMatch(/overflow-x:\s*auto/);
    expect(rule('.table-card')).toMatch(/overflow:\s*hidden/);
  });

  it('draws the focus ring inside the region, where the card does not clip it', () => {
    expect(rule('.table-scroll:focus-visible')).toMatch(/outline:\s*2px solid var\(--color-accent\)/);
    expect(rule('.table-scroll:focus-visible')).toMatch(/outline-offset:\s*-2px/);
  });

  it('never wraps a role or status badge, so the pill keeps its shape ("Davet edildi" at 360 px)', () => {
    expect(rule('.role-badge,\n.status-badge')).toMatch(/white-space:\s*nowrap/);
  });

  it('keeps an e-mail address on one line, so it never breaks mid-word (B-24)', () => {
    expect(rule('.users-table td:nth-child(2)')).toMatch(/white-space:\s*nowrap/);
    expect(rule('.users-table td:nth-child(2)')).not.toMatch(/overflow-wrap:\s*anywhere/);
  });
});

/** The declarations of every top-level rule that lists this selector, alone or in a group, joined. */
const rulesOf = (selector: string) =>
  css
    .replace(/\/\*[\s\S]*?\*\//g, '')
    .split('}')
    .map((block) => block.split('{'))
    .filter(([selectors]) => selectors.split(',').some((s) => s.trim() === selector))
    .map(([, declarations]) => declarations)
    .join('\n');

describe('Positions table and details with a long title (spec 0008, VERIFY round 1, M-1)', () => {
  it('has its own table rules, so the users table e-mail no-wrap rule never reaches the Title column', () => {
    expect(css).toMatch(/\n\.users-table,\n\.positions-table \{/);
    expect(css).not.toMatch(/\.positions-table td:nth-child\(2\)/);
    expect(rulesOf('.positions-table td')).not.toMatch(/white-space:\s*nowrap/);
  });

  it('wraps a title, unit or name anywhere, even one without spaces, so no column leaves the card', () => {
    expect(rulesOf('.positions-table td')).toMatch(/overflow-wrap:\s*anywhere/);
    expect(rule('.positions-table .position-title-cell')).toMatch(/min-width:/);
    expect(rule('.positions-table .position-text-cell')).toMatch(/min-width:/);
  });

  it('wraps the title in the details heading, even without spaces', () => {
    expect(rule('.position-heading')).toMatch(/overflow-wrap:\s*anywhere/);
  });
});

describe('Position details values with long unbroken text (spec 0008, review round 3, Low-2)', () => {
  const positionDetails = readFileSync(join(import.meta.dirname, '..', 'pages', 'PositionDetailsPage.tsx'), 'utf8');

  it('wraps a unit or hiring-manager value anywhere, so it never leaves its column', () => {
    expect(positionDetails).toContain('className="details-list position-details-list"');
    expect(rulesOf('.position-details-list dd')).toMatch(/overflow-wrap:\s*anywhere/);
  });

  it('leaves User details as it was: the shared details values get no wrapping rule', () => {
    expect(rulesOf('.details-list dd')).not.toMatch(/overflow-wrap/);
  });
});
