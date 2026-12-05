import { render, screen, within } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { describe, expect, it } from 'vitest';
import { createI18n } from '../i18n/i18n';
import { HistoryCard } from './HistoryCard';
import type { HistoryLine } from './pipelineApi';

const lines: HistoryLine[] = [
  { at: '2026-12-01T09:00:00Z', actorName: 'Sena Specialist', action: 'Added', fromStage: null, toStage: 'Screening', archiveReason: null, rationale: null },
  { at: '2026-12-02T09:00:00Z', actorName: 'Mert Manager', action: 'Moved', fromStage: 'Screening', toStage: 'Interview', archiveReason: null, rationale: '<script>alert(1)</script>\n\n  indented' },
  { at: '2026-12-03T09:00:00Z', actorName: 'Mert Manager', action: 'Archived', fromStage: 'Interview', toStage: 'Interview', archiveReason: 'PositionClosedOrFilled', rationale: 'The position was filled.' },
  { at: '2026-12-04T09:00:00Z', actorName: 'Sena Specialist', action: 'Restored', fromStage: 'Interview', toStage: 'Interview', archiveReason: null, rationale: 'Reopened for a second hire.' },
];

function renderIn(language: string) {
  const i18n = createI18n({});
  void i18n.changeLanguage(language);
  return render(
    <I18nextProvider i18n={i18n}>
      <HistoryCard history={lines} />
    </I18nextProvider>,
  );
}

describe('History card (spec 0011, Requirement 6, AC-1)', () => {
  it('names each action in order and keeps the rationale as written: markup as text, line breaks and spaces kept', () => {
    const { container } = renderIn('en');

    const items = within(screen.getByRole('region', { name: 'History' })).getAllByRole('listitem');
    expect(items.map((item) => item.querySelector('.history-action')!.textContent)).toEqual([
      'Added in Screening',
      'Moved Screening → Interview',
      'Archived — Position closed or filled',
      'Restored to Interview',
    ]);
    const rationale = items[1].querySelector('.history-rationale')!;
    expect(rationale.textContent).toBe('<script>alert(1)</script>\n\n  indented');
    expect(container.querySelector('script')).toBeNull();
  });

  it('works in Turkish', () => {
    renderIn('tr');

    const items = within(screen.getByRole('region', { name: 'Geçmiş' })).getAllByRole('listitem');
    expect(items.map((item) => item.querySelector('.history-action')!.textContent)).toEqual([
      'Ön değerlendirme aşamasına eklendi',
      'Ön değerlendirme → Mülakat taşındı',
      'Arşivlendi — Pozisyon kapandı veya doldu',
      'Mülakat aşamasına geri yüklendi',
    ]);
  });
});
