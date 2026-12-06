import { useCallback, useSyncExternalStore } from 'react';

/**
 * Whether a media query matches now, kept up to date (spec 0017: the comparison renders one layout at a time, so only one
 * is in the page). Where the browser has no `matchMedia` (tests' jsdom), the wide layout is assumed; a test stubs
 * `window.matchMedia` for the narrow one.
 */
export function useMediaQuery(query: string): boolean {
  const subscribe = useCallback(
    (onChange: () => void) => {
      if (typeof window.matchMedia !== 'function') return () => undefined;
      const list = window.matchMedia(query);
      list.addEventListener('change', onChange);
      return () => list.removeEventListener('change', onChange);
    },
    [query],
  );
  const matches = useCallback(() => (typeof window.matchMedia === 'function' ? window.matchMedia(query).matches : true), [query]);
  return useSyncExternalStore(subscribe, matches, () => true);
}

/** The comparison's breakpoint (spec 0017, Mobile): from 768 px the grid is a table, below it one card per criterion. */
export const WIDE = '(min-width: 768px)';
