import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { I18nextProvider } from 'react-i18next';
import { describe, expect, it, vi } from 'vitest';
import { App } from '../App';
import { createI18n } from './i18n';

/** A storage the browser refuses to use (site data blocked, quota exceeded). */
const blockedStorage = {
  getItem: () => {
    throw new DOMException('blocked', 'SecurityError');
  },
  setItem: () => {
    throw new DOMException('full', 'QuotaExceededError');
  },
} as unknown as Storage;

describe('blocked browser storage (spec 0001, Requirement 3; review round 1, L-3)', () => {
  it('still opens in English and switches language without persisting', async () => {
    const i18n = createI18n({ storage: blockedStorage });
    render(
      <I18nextProvider i18n={i18n}>
        <App />
      </I18nextProvider>,
    );

    expect(await screen.findByText('All systems running')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Türkçe' }));
    expect(await screen.findByText('Tüm sistemler çalışıyor')).toBeInTheDocument();
  });
});

describe('browser storage that cannot even be read (review round 2, Low-1)', () => {
  it('opens in English when reading window.localStorage throws', async () => {
    const blocked = vi.spyOn(window, 'localStorage', 'get').mockImplementation(() => {
      throw new DOMException('blocked', 'SecurityError');
    });
    const i18n = createI18n();
    blocked.mockRestore(); // only i18n start-up meets the blocked getter; the shared test cleanup may read storage again
    render(
      <I18nextProvider i18n={i18n}>
        <App />
      </I18nextProvider>,
    );

    expect(await screen.findByText('All systems running')).toBeInTheDocument();
  });
});
