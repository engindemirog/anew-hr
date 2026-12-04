import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { CurrentUser } from '../auth/useAuth';
import { Sidebar } from './Sidebar';
import { TopBar } from './TopBar';

const SIDEBAR_ID = 'app-sidebar';

/**
 * The signed-in frame (spec 0003, AC-1, AC-8, AC-9): skip link → sidebar → top bar → main.
 * Below 768 px the stylesheet hides the sidebar until the menu button opens it.
 */
export function AppFrame({ user, children }: { user: CurrentUser; children: ReactNode }) {
  const { t } = useTranslation();
  const [menuOpen, setMenuOpen] = useState(false);
  const menuButton = useRef<HTMLButtonElement>(null);
  const sidebar = useRef<HTMLDivElement>(null);
  const main = useRef<HTMLElement>(null);
  const returnFocus = useRef(false);

  /**
   * Closes the open menu; focus goes back to the menu button once the page beside the drawer is no
   * longer inert (an inert button cannot take focus), so the effect below moves it after render.
   */
  const closeMenu = useCallback(() => {
    returnFocus.current = true;
    setMenuOpen(false);
  }, []);

  useEffect(() => {
    if (menuOpen || !returnFocus.current) return;
    returnFocus.current = false;
    menuButton.current?.focus();
  }, [menuOpen]);

  // Open: focus goes to the first destination and Tab stays in the drawer (the page beside it is
  // inert). Escape closes and returns focus to the button.
  useEffect(() => {
    if (!menuOpen) return;
    sidebar.current?.querySelector('a')?.focus();
    function onKeyDown(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        closeMenu();
        return;
      }
      if (event.key !== 'Tab') return;
      const destinations = Array.from(sidebar.current?.querySelectorAll<HTMLElement>('a[href]') ?? []);
      if (destinations.length === 0) return;
      const first = destinations[0];
      const last = destinations[destinations.length - 1];
      const inside = destinations.includes(document.activeElement as HTMLElement);
      if (event.shiftKey && (document.activeElement === first || !inside)) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && (document.activeElement === last || !inside)) {
        event.preventDefault();
        first.focus();
      }
    }
    document.addEventListener('keydown', onKeyDown);
    return () => document.removeEventListener('keydown', onKeyDown);
  }, [menuOpen, closeMenu]);

  return (
    <div className="app-frame" data-menu-open={menuOpen ? '' : undefined}>
      <a
        href="#main-content"
        className="skip-link"
        onClick={(event) => {
          event.preventDefault();
          main.current?.focus();
        }}
      >
        {t('shell.skipToContent')}
      </a>
      {/* Pointer users close the open menu by tapping beside it; keyboard users have Escape. */}
      {menuOpen && (
        <div
          className="menu-backdrop"
          aria-hidden="true"
          onClick={closeMenu}
        />
      )}
      <Sidebar id={SIDEBAR_ID} ref={sidebar} user={user} onNavigate={() => {
          if (menuOpen) closeMenu();
        }} />
      <div className="app-body" inert={menuOpen}>
        <TopBar
          user={user}
          menuOpen={menuOpen}
          menuControls={SIDEBAR_ID}
          menuButtonRef={menuButton}
          onMenuToggle={() => setMenuOpen((open) => !open)}
        />
        <main id="main-content" ref={main} tabIndex={-1} className="app-main">
          {children}
        </main>
      </div>
    </div>
  );
}
