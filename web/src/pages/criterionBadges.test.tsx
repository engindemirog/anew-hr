import { render, screen } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { describe, expect, it } from 'vitest';
import { createI18n } from '../i18n/i18n';
import { CriterionTypeBadge, CRITERION_TYPES, criteriaUrl, criterionUrl } from './criterionBadges';

describe('Criterion type badges (spec 0009, AC-9)', () => {
  it.each([
    ['en', 'Must-have', 'Nice-to-have'],
    ['tr', 'Olmazsa olmaz', 'Olsa iyi olur'],
  ])('says the type in words in %s, in a neutral pill of its own', async (language, required, preferred) => {
    const i18n = createI18n({});
    await i18n.changeLanguage(language);
    render(
      <I18nextProvider i18n={i18n}>
        {CRITERION_TYPES.map((type) => (
          <CriterionTypeBadge key={type} type={type} />
        ))}
      </I18nextProvider>,
    );

    expect(screen.getByText(required)).toHaveClass('criterion-type-badge', 'criterion-type-Required');
    expect(screen.getByText(preferred)).toHaveClass('criterion-type-badge', 'criterion-type-Preferred');
    for (const badge of document.querySelectorAll('.criterion-type-badge')) {
      // Never a verdict's or a status's colour class (Met green, Uncertain amber, NotMet red).
      expect(badge.className).not.toMatch(/status-badge|role-badge|success|warning|danger|position-status/);
    }
  });

  it('addresses criteria under their position, ids escaped', () => {
    expect(criteriaUrl('p 1')).toBe('/api/v1/positions/p%201/criteria');
    expect(criterionUrl('p-1', 'c/2')).toBe('/api/v1/positions/p-1/criteria/c%2F2');
  });
});
