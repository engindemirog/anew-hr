import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, Navigate, Route, Routes } from 'react-router';
import { useAuth } from './auth/useAuth';
import { HomePage } from './pages/HomePage';
import { SetupPage } from './pages/SetupPage';
import { SignInPage } from './pages/SignInPage';
import { UsersPage } from './pages/UsersPage';
import { AuthLayout } from './shell/AuthLayout';
import { LanguageSwitch } from './shell/LanguageSwitch';
import { StatusPanel } from './system/StatusPanel';

/**
 * The shell (spec 0001) with the screens of spec 0002. Markup only: semantic elements and stable
 * class names; the visual design is applied later without touching behaviour or tests.
 * The system status sits before <main>, so the shell's keyboard order stays as in spec 0001.
 */
export function App() {
  const { t } = useTranslation();
  const { state, signOut } = useAuth();

  if (state.kind !== 'signed-in') {
    return (
      <AuthLayout busy={state.kind === 'checking'}>
        <Screens />
      </AuthLayout>
    );
  }

  return (
    <div className="app-shell">
      <header className="app-bar">
        <h1 className="app-title">{t('shell.title')}</h1>
        <p className="app-tagline">{t('shell.tagline')}</p>
        <LanguageSwitch />
        {state.kind === 'signed-in' && (
          <>
            <nav aria-label={t('nav.label')} className="app-nav">
              <ul>
                <li>
                  <Link to="/">{t('nav.home')}</Link>
                </li>
                {state.user.role === 'Admin' && (
                  <li>
                    <Link to="/users">{t('nav.users')}</Link>
                  </li>
                )}
              </ul>
            </nav>
            <div className="session-summary">
              <span className="session-user">{state.user.fullName}</span>
              <SignOutButton signOut={signOut} />
            </div>
          </>
        )}
      </header>
      <StatusPanel />
      <main className="app-main">
        <Screens />
      </main>
    </div>
  );
}

/** Sign out; when it fails the person stays signed in and is told so (review round 1, L-6). */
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

function Screens() {
  const { t } = useTranslation();
  const { state, retry } = useAuth();

  switch (state.kind) {
    case 'checking':
      return (
        // Not a live region: the system status panel above is the page's status (spec 0001, AC-6).
        <p className="app-checking">{t('app.checking')}</p>
      );
    case 'unavailable':
      return (
        <div className="app-unavailable">
          <p role="alert">{t('app.unavailable')}</p>
          <button type="button" onClick={retry}>
            {t('app.retry')}
          </button>
        </div>
      );
    case 'setup-required':
      return (
        <Routes>
          <Route path="/setup" element={<SetupPage />} />
          <Route path="*" element={<Navigate to="/setup" replace />} />
        </Routes>
      );
    case 'signed-out':
      return (
        <Routes>
          <Route path="/sign-in" element={<SignInPage notice={state.notice} />} />
          <Route path="*" element={<Navigate to="/sign-in" replace />} />
        </Routes>
      );
    case 'signed-in':
      return (
        <Routes>
          <Route path="/" element={<HomePage user={state.user} />} />
          <Route path="/users" element={<UsersPage organizationName={state.user.organizationName} />} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      );
  }
}
