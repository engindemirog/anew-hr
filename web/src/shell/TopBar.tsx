import { useState, type RefObject } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { useAuth, type CurrentUser } from '../auth/useAuth';
import { CloseIcon, MenuIcon } from './icons';
import { LanguageSwitch } from './LanguageSwitch';

/** First letter of the first and last word, upper-cased in the current language ("ılgın şen" → "IŞ" in Turkish). */
export function initials(fullName: string, locale: string): string {
  const words = fullName.trim().split(/\s+/).filter(Boolean);
  const picked = words.length > 1 ? [words[0], words[words.length - 1]] : words;
  return picked
    .map((word) => Array.from(word)[0])
    .join('')
    .toLocaleUpperCase(locale);
}

interface TopBarProps {
  user: CurrentUser;
  menuOpen: boolean;
  menuControls: string;
  menuButtonRef: RefObject<HTMLButtonElement | null>;
  onMenuToggle: () => void;
}

/** Spec 0003, AC-1: screen title; language, the person (name, role, initials) and sign out. */
export function TopBar({ user, menuOpen, menuControls, menuButtonRef, onMenuToggle }: TopBarProps) {
  const { t, i18n } = useTranslation();
  const { pathname } = useLocation();
  const { signOut } = useAuth();
  const title = pathname.startsWith('/users')
    ? t('nav.users')
    : pathname.startsWith('/languages')
      ? t('nav.languages')
      : pathname.startsWith('/engine-provider')
        ? t('engineProvider.nav')
      : pathname.startsWith('/integration-keys')
        ? t('integrationKeys.nav')
      : pathname.startsWith('/webhooks')
        ? t('webhooks.nav')
      : pathname.startsWith('/security')
        ? t('nav.security')
        : /^\/positions\/[^/]+\/(pipeline|compare)$/.test(pathname) || pathname.startsWith('/applications')
          ? t('pipeline.nav')
          : pathname.startsWith('/positions')
            ? t('recruiting.nav')
            : pathname.startsWith('/candidates')
              ? t('candidates.nav')
              : t('nav.home');

  return (
    <header className="topbar">
      <button
        ref={menuButtonRef}
        type="button"
        className="menu-button"
        aria-expanded={menuOpen}
        aria-controls={menuControls}
        aria-label={menuOpen ? t('shell.menu.close') : t('shell.menu.open')}
        onClick={onMenuToggle}
      >
        {menuOpen ? <CloseIcon /> : <MenuIcon />}
      </button>
      <p className="topbar-title">{title}</p>
      <div className="topbar-actions">
        <LanguageSwitch />
        <div className="session-summary">
          <span className="session-user">{t('session.user', { name: user.fullName, role: t(`roles.${user.role}`) })}</span>
          <span className="avatar" aria-hidden="true">
            {initials(user.fullName, i18n.resolvedLanguage ?? 'en')}
          </span>
          <SignOutButton signOut={signOut} />
        </div>
      </div>
    </header>
  );
}

/** Sign out; when it fails the person stays signed in and is told so (spec 0002, review round 1, L-6). */
function SignOutButton({ signOut }: { signOut: () => Promise<void> }) {
  const { t } = useTranslation();
  const [failed, setFailed] = useState(false);

  async function onClick() {
    setFailed(false);
    try {
      await signOut();
    } catch {
      setFailed(true);
    }
  }

  return (
    <>
      <button type="button" className="sign-out" onClick={() => void onClick()}>
        {t('session.signOut')}
      </button>
      {failed && (
        <p role="alert" className="sign-out-error">
          {t('session.signOutFailed')}
        </p>
      )}
    </>
  );
}
