import { screen, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { languagesReturn } from '../test/handlers';
import { rawKeysIn } from '../test/rawKeys';
import { renderApp } from '../test/renderApp';
import { server } from '../test/server';
import { LANGUAGE_STORAGE_KEY } from './i18n';
import { textsUrl } from './LanguagesProvider';
import en from './locales/en.json';
import tr from './locales/tr.json';

type Tree = { [key: string]: string | Tree };

const deutschWithTurkishDefault = [
  { tag: 'en', name: 'English', isDefault: false, isBuiltIn: true },
  { tag: 'tr', name: 'Türkçe', isDefault: true, isBuiltIn: true },
  { tag: 'de', name: 'Deutsch', isDefault: false, isBuiltIn: false },
];

/** Deutsch has only the tagline and the healthy status; Turkish lacks the status heading, so English shows it. */
function partialDeutsch(texts: Record<string, string> = { 'shell.tagline': 'Jede Entscheidung hat Belege.', 'status.healthy': 'Alles läuft' }) {
  const turkishWithoutHeading = structuredClone(tr) as Tree;
  delete (turkishWithoutHeading.status as Tree).heading;
  server.use(languagesReturn(deutschWithTurkishDefault), http.get(textsUrl('de'), () => HttpResponse.json(texts)));
  window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'de');
  return renderApp({ en: { translation: en }, tr: { translation: turkishWithoutHeading } });
}

describe('fallback chain (spec 0006, AC-5, BR-12d)', () => {
  it('shows Deutsch where translated, then Türkçe (the default), then English, and never a raw key', async () => {
    const { container, missingKeys } = partialDeutsch();

    expect(await screen.findByText('Jede Entscheidung hat Belege.')).toBeInTheDocument(); // de
    expect(await screen.findByText('Alles läuft')).toBeInTheDocument(); // de
    expect(screen.getByText('Veritabanına erişiliyor')).toBeInTheDocument(); // missing in de: tr, the default
    expect(screen.getByText('System status')).toBeInTheDocument(); // missing in de and tr: en
    expect(document.documentElement.lang).toBe('de');
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys).toEqual([]);
  });

  it('with English as the default, a missing text is English', async () => {
    server.use(
      languagesReturn([
        { tag: 'en', name: 'English', isDefault: true, isBuiltIn: true },
        { tag: 'de', name: 'Deutsch', isDefault: false, isBuiltIn: false },
      ]),
      http.get(textsUrl('de'), () => HttpResponse.json({ 'status.healthy': 'Alles läuft' })),
    );
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'de');
    renderApp();

    expect(await screen.findByText('Alles läuft')).toBeInTheDocument();
    expect(screen.getByText('Every decision has evidence.')).toBeInTheDocument();
  });

  it('falls back through the chain when the texts cannot be fetched', async () => {
    server.use(languagesReturn(deutschWithTurkishDefault), http.get(textsUrl('de'), () => HttpResponse.error()));
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'de');
    const { container } = renderApp();

    expect(await screen.findByText('Her kararın kanıtı var.')).toBeInTheDocument();
    expect(rawKeysIn(container)).toEqual([]);
  });
});

describe('a text missing everywhere (spec 0006, AC-5; VERIFY round 1, F-3)', () => {
  it('renders empty, not its key, when Deutsch, the default and English all lack it', async () => {
    const without = (tree: Tree) => {
      const copy = structuredClone(tree);
      delete (copy.shell as Tree).tagline;
      return copy;
    };
    server.use(languagesReturn(deutschWithTurkishDefault), http.get(textsUrl('de'), () => HttpResponse.json({ 'status.healthy': 'Alles läuft' })));
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, 'de');
    const { container, missingKeys } = renderApp({ en: { translation: without(en as Tree) }, tr: { translation: without(tr as Tree) } });

    expect(await screen.findByText('Alles läuft')).toBeInTheDocument();
    expect(container.querySelector('.app-tagline')?.textContent).toBe('');
    expect(rawKeysIn(container)).toEqual([]);
    expect(missingKeys.some((key) => key.endsWith(':shell.tagline'))).toBe(true);
  });
});

describe('translations are text only (spec 0006, AC-4)', () => {
  it('shows <b> and <script> literally and runs nothing', async () => {
    const markup = '<b>Belege</b><script>window.__injected = true</script>';
    const { container } = partialDeutsch({ 'shell.tagline': markup });

    expect(await screen.findByText(markup)).toBeInTheDocument();
    expect(container.querySelector('script')).toBeNull();
    expect(container.querySelector('b')).toBeNull();
    await waitFor(() => expect((window as unknown as { __injected?: boolean }).__injected).toBeUndefined());
  });
});

describe('translations are not i18next syntax (spec 0006, review round 1, M-1)', () => {
  it('shows a stored $t(shell.title) literally and nothing throws', async () => {
    partialDeutsch({ 'shell.tagline': '$t(shell.title)', 'status.healthy': 'Alles läuft' });

    expect(await screen.findByText('$t(shell.title)')).toBeInTheDocument();
    expect(screen.getByText('Alles läuft')).toBeInTheDocument();
  });

  it('a three-key $t() cycle renders literally and does not blank the app', async () => {
    const cycle = { 'shell.tagline': '$t(status.healthy)', 'status.healthy': '$t(status.heading)', 'status.heading': '$t(shell.tagline)' };
    partialDeutsch(cycle);

    expect(await screen.findByText('$t(status.healthy)')).toBeInTheDocument();
    expect(screen.getByText('$t(status.heading)')).toBeInTheDocument();
    expect(screen.getByText('$t(shell.tagline)')).toBeInTheDocument();
  });
});
