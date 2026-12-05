import { render, screen } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { describe, expect, it } from 'vitest';
import { createI18n } from '../i18n/i18n';
import { outcomeTone, TestOutcomeBadge } from './engineBadges';
import { CONNECTION_TEST_OUTCOMES, engineFieldError, engineRemoveUrl, type ConnectionTestOutcome } from './engineProviderApi';

function show(outcome: ConnectionTestOutcome | null, language = 'en') {
  const missing: string[] = [];
  const i18n = createI18n({ onMissingKey: (lng, key) => missing.push(`${lng}:${key}`) });
  void i18n.changeLanguage(language);
  render(
    <I18nextProvider i18n={i18n}>
      <TestOutcomeBadge outcome={outcome} />
    </I18nextProvider>,
  );
  return missing;
}

describe('connection test outcome badges (spec 0013, AC-10, Design reference)', () => {
  it.each([
    ['Connected', 'Connected', 'Bağlandı', 'success'],
    ['KeyRejected', 'Key rejected', 'Anahtar reddedildi', 'danger'],
    ['ModelNotAvailable', 'Model not available', 'Model kullanılamıyor', 'danger'],
    ['Unreachable', 'Provider unreachable', 'Sağlayıcıya ulaşılamıyor', 'danger'],
    ['RateLimited', 'Rate limited', 'İstek sınırı aşıldı', 'warning'],
    [null, 'Not tested', 'Test edilmedi', 'neutral'],
  ] as const)('%s: the word in en and tr, in its tone (never colour alone)', (outcome, en, tr, tone) => {
    expect(show(outcome)).toEqual([]);
    expect(screen.getByText(en)).toHaveClass('status-badge', `engine-outcome-${tone}`);
    expect(show(outcome, 'tr')).toEqual([]);
    expect(screen.getByText(tr)).toHaveClass(`engine-outcome-${tone}`);
  });

  it('covers every outcome the server answers', () => {
    expect(CONNECTION_TEST_OUTCOMES.map(outcomeTone)).toEqual(['success', 'danger', 'danger', 'danger', 'warning']);
  });
});

describe('engine provider API helpers (spec 0013)', () => {
  it('maps the server key codes to their texts and anything else to the generic one', () => {
    expect(engineFieldError('apiKey', 'engine-provider.key-too-short')).toBe('engineProvider.keyTooShort');
    expect(engineFieldError('apiKey', 'engine-provider.key-too-long')).toBe('engineProvider.keyTooLong');
    expect(engineFieldError('apiKey', 'engine-provider.key-invalid-characters')).toBe('engineProvider.keyInvalidCharacters');
    expect(engineFieldError('apiKey', 'validation.required')).toBe('engineProvider.keyRequired');
    expect(engineFieldError('apiKey', 'something-new')).toBe('validation.invalid');
    expect(engineFieldError('model', 'engine-provider.model-unknown')).toBe('engineProvider.choiceUnknown');
    expect(engineFieldError('apiKey', undefined)).toBeUndefined();
  });

  it('sends the version with a removal', () => {
    expect(engineRemoveUrl(701)).toBe('/api/v1/engine-provider?version=701');
  });
});
