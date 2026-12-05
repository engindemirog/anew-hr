import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

/** Every innermost rule (a selector list and its declarations); a rule inside an @-block is listed on its own too. */
const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => ({ selectors: m[1].trim(), declarations: m[2] }));

/** The declarations of every rule that lists this selector, alone or in a group, joined. */
const rulesOf = (selector: string) =>
  rules
    .filter((rule) => rule.selectors.split(',').some((s) => s.trim() === selector))
    .map(({ declarations }) => declarations)
    .join('\n');

describe('Engine provider styles (spec 0013, Design reference, AC-10)', () => {
  it('lays the set-up card out as brief Screen 1 key-value rows, label left and value right, at every width (VERIFY Info-3)', () => {
    expect(rulesOf('.engine-info .profile-item')).toMatch(/flex-wrap:\s*nowrap/);
    expect(rulesOf('.engine-info dt')).toMatch(/flex:\s*0 1 auto/);
    expect(rulesOf('.engine-info dt')).toMatch(/min-width:\s*min-content/);
    expect(rulesOf('.engine-info dd')).toMatch(/flex:\s*1 1 0/);
    expect(rulesOf('.engine-info dd')).toMatch(/text-align:\s*end/);
    // The rows start at the title's rule and their lines run from edge to edge of the card, as on the Assessment card.
    expect(rulesOf('.engine-info')).toMatch(/margin:\s*calc\(-1 \* var\(--space-5\)\) calc\(-1 \* var\(--space-5\)\) 0/);
    // No rule (a media rule included) puts the rows back to wrapping.
    expect(css).not.toMatch(/\.engine-info \.profile-item\s*\{[^}]*flex-wrap:\s*wrap/);
  });

  it('lets the form heading’s rule span the whole card while the fields keep their width (VERIFY Info-3)', () => {
    expect(rulesOf('.engine-form')).not.toMatch(/max-width/);
    expect(rulesOf('.engine-form > .form-field')).toMatch(/max-width:\s*32rem/);
    expect(rulesOf('.engine-form > .form-actions')).toMatch(/max-width:\s*32rem/);
  });

  it('shows a busy button that stays focusable as busy, not as unavailable (VERIFY L-1)', () => {
    expect(rulesOf(".engine-action[aria-busy='true']")).toMatch(/cursor:\s*progress/);
  });
});
