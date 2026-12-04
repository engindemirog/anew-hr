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
