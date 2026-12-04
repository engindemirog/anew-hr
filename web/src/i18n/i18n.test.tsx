import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import en from './locales/en.json';
import tr from './locales/tr.json';

type Tree = { [key: string]: string | Tree };
const keysOf = (tree: Tree, prefix = ''): string[] =>
  Object.entries(tree).flatMap(([key, value]) =>
    typeof value === 'string' ? [`${prefix}${key}`] : keysOf(value, `${prefix}${key}.`),
  );
const allKeys = keysOf(en as Tree);

describe('translations (spec 0001, AC-5)', () => {
  it('shows English for a text missing in Turkish', async () => {
    const turkishWithoutTagline = structuredClone(tr) as Tree;
    delete (turkishWithoutTagline.shell as Tree).tagline;
    const { i18n } = renderApp({ en: { translation: en }, tr: { translation: turkishWithoutTagline } });
    await i18n.changeLanguage('tr');

    expect(await screen.findByText('Sistem durumu')).toBeInTheDocument();
    expect(screen.getByText('Every decision has evidence.')).toBeInTheDocument();
  });

  it('never renders a raw key, even when a text is missing everywhere', async () => {
    const englishWithoutTagline = structuredClone(en) as Tree;
    delete (englishWithoutTagline.shell as Tree).tagline;
    const { container, missingKeys } = renderApp({ en: { translation: englishWithoutTagline }, tr: { translation: tr } });
    await screen.findByText('All systems running');

    expect(rawKeysIn(container)).toEqual([]);
    expect(container.querySelector('.app-tagline')?.textContent).toBe(''); // missing everywhere: empty, not the key
    expect(missingKeys).toContain('en:shell.tagline');
  });

  it.each(['en', 'tr'])('renders no raw key and misses no key in %s', async (language) => {
    const { container, missingKeys, i18n } = renderApp();
    await i18n.changeLanguage(language);
    await screen.findByRole('button', { name: 'English' });
    await screen.findByText(language === 'en' ? 'All systems running' : 'Tüm sistemler çalışıyor');

    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });

  it('has a Turkish text for every English key', () => {
    expect(keysOf(tr as Tree).sort()).toEqual([...allKeys].sort());
  });

  it('keeps the chosen language when the status arrives later', async () => {
    renderApp();
    await userEvent.click(screen.getByRole('button', { name: 'Türkçe' }));
    expect(await screen.findByText('Tüm sistemler çalışıyor')).toBeInTheDocument();
  });
});
