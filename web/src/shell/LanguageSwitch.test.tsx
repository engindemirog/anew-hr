import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { LANGUAGE_STORAGE_KEY } from '../i18n/i18n';
import { renderApp } from '../test/renderApp';

const englishShell = ['ANEW HR', 'Every decision has evidence.', 'System status', 'All systems running', 'Version 0.1.0', 'Database reachable'];
const turkishShell = ['ANEW HR', 'Her kararın kanıtı var.', 'Sistem durumu', 'Tüm sistemler çalışıyor', 'Sürüm 0.1.0', 'Veritabanına erişiliyor'];

describe('LanguageSwitch (spec 0001, AC-4)', () => {
  it('shows every shell text in English by default', async () => {
    renderApp();
    await screen.findByText('All systems running');
    for (const text of englishShell) {
      expect(screen.getByText(text)).toBeInTheDocument();
    }
    expect(screen.getByRole('group', { name: 'Language' })).toBeInTheDocument();
    expect(document.documentElement.lang).toBe('en');
  });

  it('switches every shell text to Turkish', async () => {
    renderApp();
    await screen.findByText('All systems running');

    await userEvent.click(screen.getByRole('button', { name: 'Türkçe' }));

    for (const text of turkishShell) {
      expect(await screen.findByText(text)).toBeInTheDocument();
    }
    expect(screen.getByRole('group', { name: 'Dil' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Türkçe' })).toHaveAttribute('aria-pressed', 'true');
    expect(document.documentElement.lang).toBe('tr');
  });

  it('keeps Turkish after a reload', async () => {
    const first = renderApp();
    await screen.findByText('All systems running');
    await userEvent.click(screen.getByRole('button', { name: 'Türkçe' }));
    await screen.findByText('Tüm sistemler çalışıyor');
    first.unmount();

    expect(window.localStorage.getItem(LANGUAGE_STORAGE_KEY)).toBe('tr');
    renderApp(); // a reload builds a new i18n instance from storage, as main.tsx does

    expect(await screen.findByText('Tüm sistemler çalışıyor')).toBeInTheDocument();
    expect(screen.getByText('Her kararın kanıtı var.')).toBeInTheDocument();
  });

  it('falls back to English for an unknown stored language', async () => {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'xx');
    renderApp();
    expect(await screen.findByText('All systems running')).toBeInTheDocument();
  });
});
