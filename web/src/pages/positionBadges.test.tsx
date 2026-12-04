import { render, screen } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { describe, expect, it } from 'vitest';
import { createI18n } from '../i18n/i18n';
import { PositionStatusBadge } from './positionBadges';

function renderBadge(status: 'Draft' | 'Open' | 'Closed', language = 'en') {
  const i18n = createI18n({});
  void i18n.changeLanguage(language);
  return render(
    <I18nextProvider i18n={i18n}>
      <PositionStatusBadge status={status} />
    </I18nextProvider>,
  );
}

describe('Position status badge (spec 0008, User experience: never colour alone)', () => {
  it.each([
    ['Draft', 'Draft', 'Taslak'],
    ['Open', 'Open', 'Açık'],
    ['Closed', 'Closed', 'Kapalı'],
  ] as const)('shows %s with its word in English and Turkish and its colour class', (status, english, turkish) => {
    renderBadge(status);
    expect(screen.getByText(english)).toHaveClass('status-badge', `position-status-${status}`);
    renderBadge(status, 'tr');
    expect(screen.getByText(turkish)).toHaveClass('status-badge', `position-status-${status}`);
  });
});
