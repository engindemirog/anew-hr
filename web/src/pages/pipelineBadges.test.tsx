import { render, screen } from '@testing-library/react';
import type { ReactNode } from 'react';
import { I18nextProvider } from 'react-i18next';
import { describe, expect, it } from 'vitest';
import { createI18n } from '../i18n/i18n';
import { ArchivedBadge, ArchiveReasonBadge, MaskedScreeningBadge } from './pipelineBadges';

function renderIn(language: string, badge: ReactNode) {
  const i18n = createI18n({});
  void i18n.changeLanguage(language);
  return render(<I18nextProvider i18n={i18n}>{badge}</I18nextProvider>);
}

describe('Pipeline badges (spec 0011, Design reference: the word always shown, never colour alone)', () => {
  it.each([
    ['DoesNotMeetCriteria', 'Does not meet the criteria', 'Kriterleri karşılamıyor'],
    ['CandidateWithdrew', 'Candidate withdrew', 'Aday çekildi'],
    ['NoResponse', 'No response from the candidate', 'Adaydan yanıt yok'],
    ['OfferDeclined', 'Offer declined', 'Teklif reddedildi'],
    ['PositionClosedOrFilled', 'Position closed or filled', 'Pozisyon kapandı veya doldu'],
    ['Other', 'Other', 'Diğer'],
  ] as const)('shows the reason %s in grey with its words in English and Turkish', (reason, english, turkish) => {
    renderIn('en', <ArchiveReasonBadge reason={reason} />);
    expect(screen.getByText(english)).toHaveClass('status-badge', 'archive-reason-badge');
    renderIn('tr', <ArchiveReasonBadge reason={reason} />);
    expect(screen.getByText(turkish)).toHaveClass('status-badge', 'archive-reason-badge');
  });

  it('shows ARCHIVED in grey and MASKED SCREENING in violet, with their words', () => {
    renderIn('en', <ArchivedBadge />);
    expect(screen.getByText('Archived')).toHaveClass('status-badge', 'archived-badge');
    renderIn('tr', <MaskedScreeningBadge />);
    expect(screen.getByText('Maskeli ilk değerlendirme')).toHaveClass('status-badge', 'masked-badge');
  });
});
