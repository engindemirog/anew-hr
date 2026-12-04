import { describe, expect, it } from 'vitest';
import { isPlainText, placeholdersMatch } from './languageApi';

describe('the client mirror of the translation checks (spec 0006, AC-4; review round 1, M-1)', () => {
  it.each(['Alles läuft', 'Fassung {{version}}', '{{name}} ({{role}})', 'Preis: 5 $ (t) {x} }{'])('passes plain text and exact placeholders: %s', (text) => {
    expect(isPlainText(text)).toBe(true);
  });

  it.each(['$t(shell.title)', 'Siehe $t(shell.tagline) hier', '{{version, number}}', '{{- version}}', '{{ version }}', '{{version', 'version}}', '{{}}', '{{a.b}}', '{{{version}}}'])(
    'refuses anything i18next would interpret: %s',
    (text) => {
      expect(isPlainText(text)).toBe(false);
    },
  );

  it('still compares placeholder names as a multiset', () => {
    expect(placeholdersMatch('{{role}}: {{name}}', '{{name}} — {{role}}')).toBe(true);
    expect(placeholdersMatch('Version {{version}}', 'Fassung')).toBe(false);
  });
});
