import { render, screen } from '@testing-library/react';
import type { ReactNode } from 'react';
import { I18nextProvider } from 'react-i18next';
import { describe, expect, it } from 'vitest';
import { createI18n } from '../i18n/i18n';
import { ConsentBadge, RetentionEndedBadge, StageBadge } from './candidateBadges';

function renderIn(language: string, badge: ReactNode) {
  const i18n = createI18n({});
  void i18n.changeLanguage(language);
  return render(<I18nextProvider i18n={i18n}>{badge}</I18nextProvider>);
}

describe('Candidate badges (spec 0010, Design reference: the word always shown, never colour alone)', () => {
  it.each([
    ['Given', 'Given', 'Verildi'],
    ['NotGiven', 'Not given', 'Verilmedi'],
    ['Withdrawn', 'Withdrawn', 'Geri çekildi'],
  ] as const)('shows consent %s with its word in English and Turkish and its colour class', (status, english, turkish) => {
    renderIn('en', <ConsentBadge status={status} />);
    expect(screen.getByText(english)).toHaveClass('status-badge', `consent-status-${status}`);
    renderIn('tr', <ConsentBadge status={status} />);
    expect(screen.getByText(turkish)).toHaveClass('status-badge', `consent-status-${status}`);
  });

  it.each([
    ['Screening', 'Screening', 'Ön değerlendirme'],
    ['Interview', 'Interview', 'Mülakat'],
    ['Offer', 'Offer', 'Teklif'],
    ['Outcome', 'Outcome', 'Sonuç'],
  ] as const)('shows stage %s as a violet pill with its word', (stage, english, turkish) => {
    renderIn('en', <StageBadge stage={stage} />);
    expect(screen.getByText(english)).toHaveClass('status-badge', 'stage-badge', `stage-${stage}`);
    renderIn('tr', <StageBadge stage={stage} />);
    expect(screen.getByText(turkish)).toHaveClass('stage-badge');
  });

  it('shows an ended retention in red with its words', () => {
    renderIn('en', <RetentionEndedBadge />);
    expect(screen.getByText('Retention period ended')).toHaveClass('status-badge', 'retention-ended');
    renderIn('tr', <RetentionEndedBadge />);
    expect(screen.getByText('Saklama süresi doldu')).toHaveClass('retention-ended');
  });
});
