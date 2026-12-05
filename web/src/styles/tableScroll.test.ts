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
    expect(css).toMatch(/\n\.users-table,\n\.positions-table,\n\.candidates-table \{/); // spec 0010 joined the group (VERIFY round 1, M-1)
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

/** Every rule, top-level or inside an at-rule, as its selector list and its declarations. */
const rules = [...css.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/([^{}]+)\{([^{}]*)\}/g)].map(([, selectors, declarations]) => ({
  selectors: selectors.split(',').map((s) => s.trim()),
  declarations,
}));

/** The declarations of every rule that lists both selectors in one group, joined. */
const sharedBy = (a: string, b: string) =>
  rules
    .filter((r) => r.selectors.includes(a) && r.selectors.includes(b))
    .map((r) => r.declarations)
    .join('\n');

describe('Candidates list as the positions table card (spec 0010, VERIFY round 1, M-1)', () => {
  const candidatesPage = readFileSync(join(import.meta.dirname, '..', 'pages', 'CandidatesPage.tsx'), 'utf8');
  const candidatesBadges = readFileSync(join(import.meta.dirname, '..', 'pages', 'candidateBadges.tsx'), 'utf8');

  it('renders its table inside the shared card and sideways-scrolling region', () => {
    expect(candidatesPage).toContain('<div className="card table-card">');
    expect(candidatesPage).toContain('<div className="table-scroll" role="region"');
    expect(candidatesPage).toContain('<table className="candidates-table">');
  });

  it.each([
    ['', /width:\s*100%/],
    [' caption', /border-bottom:\s*1px solid var\(--color-border\)/],
    [' th', /text-transform:\s*uppercase/],
    [' td', /border-bottom:\s*1px solid var\(--color-border\)/],
    [' tbody tr:last-child td', /border-bottom:\s*0/],
    [' td a', /font-weight:\s*600/],
  ])('shares the positions table rule for "table%s"', (part, declaration) => {
    expect(sharedBy(`.positions-table${part}`, `.candidates-table${part}`)).toMatch(declaration);
  });

  it('shares the narrow-screen cell padding', () => {
    for (const part of [' th', ' td', ' caption']) {
      expect(sharedBy(`.positions-table${part}`, `.candidates-table${part}`)).toMatch(/padding-left:\s*var\(--space-3\)/);
    }
  });

  it('keeps a name column wide enough that names wrap between words; only an unbroken string breaks anywhere', () => {
    // 11rem: measured live, no realistic name ("Hacıosmanoğlu", "Kocabıyıkoğlu") breaks inside at 360–1440 px.
    expect(rule('.candidates-table .candidate-name-cell')).toMatch(/min-width:\s*11rem/);
    expect(rule('.candidates-table .candidate-text-cell')).toMatch(/white-space:\s*nowrap/);
    expect(candidatesPage).toContain('<td className="candidate-name-cell">');
    expect(candidatesPage).toContain('<td className="candidate-text-cell">');
    expect(rulesOf('.candidate-name-cell')).toMatch(/overflow-wrap:\s*anywhere/);
    expect(rules.filter((r) => r.selectors.some((s) => s.startsWith('.candidate'))).map((r) => r.declarations).join('\n')).not.toMatch(/word-break:\s*break-all/);
  });

  it('keeps every cell a table cell: the retention line is a flex box inside its cell, never the cell itself', () => {
    expect(rulesOf('.candidate-retention-cell')).toMatch(/display:\s*flex/);
    expect(candidatesPage).toContain('<div className="candidate-retention-cell">');
    expect(candidatesPage).not.toMatch(/<td className="[^"]*candidate-retention-cell/);
  });

  it('never wraps "Retention period ended" inside its pill; from 768 px the pill moves whole under the date, so the 1024 px card holds the five columns (spec 0010, VERIFY round 2, Info-1)', () => {
    // The pill keeps its shape everywhere: no rule lets the retention pill wrap, and in the cell it is nowrap.
    expect(rules.filter((r) => r.selectors.some((s) => s.includes('.retention-ended'))).map((r) => r.declarations).join('\n')).not.toMatch(/white-space:\s*normal/);
    expect(rule('.role-badge,\n.status-badge')).toMatch(/white-space:\s*nowrap/);
    expect(candidatesBadges).toContain('<span className="status-badge retention-ended">');
    // From 768 px the cell's flex line may wrap, so the pill goes whole onto a second line under the date.
    expect(css).toMatch(/@media \(min-width: 768px\) \{\s*\.candidates-table \.candidate-retention-cell \{\s*white-space: normal;/);
  });
});
