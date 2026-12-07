import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const css = readFileSync(join(import.meta.dirname, 'app.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

/** Every innermost rule (a selector list and its declarations). */
const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => ({ selectors: m[1].trim(), declarations: m[2] }));

const rulesOf = (selector: string) =>
  rules
    .filter((rule) => rule.selectors.split(',').some((s) => s.trim() === selector))
    .map(({ declarations }) => declarations)
    .join('\n');

describe('Webhook styles (spec 0024, AC-10)', () => {
  it('never upper-cases an endpoint name, which is user text: the Turkish screen would apply Turkish rules to it (VERIFY round 2, Info-6)', () => {
    // The delivery log's card title is a .card-title (upper case); the name inside it keeps the case it was typed in.
    expect(rulesOf('.card-title')).toMatch(/text-transform:\s*uppercase/);
    expect(rulesOf('.webhook-log-endpoint .webhook-name')).toMatch(/text-transform:\s*none/);
    expect(rulesOf('.webhooks-table .webhook-name')).toMatch(/text-transform:\s*none/);
  });
});
