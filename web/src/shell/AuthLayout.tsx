import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { StatusPanel } from '../system/StatusPanel';
import { BrandMark } from './BrandMark';
import { LanguageSwitch } from './LanguageSwitch';

/**
 * The centred card of Setup and Sign in (spec 0003, AC-5). DOM order is mark → language switch →
 * status → form, so the keyboard order of spec 0001 (English, Türkçe, Try again) is unchanged.
 */
export function AuthLayout({ busy, children }: { busy: boolean; children: ReactNode }) {
  const { t } = useTranslation();
  return (
    <div className="auth-layout">
      <div className="auth-card">
        <header className="auth-header">
          <div>
            <h1 className="app-title">
              <BrandMark />
            </h1>
            <p className="app-tagline">{t('shell.tagline')}</p>
          </div>
          <LanguageSwitch />
        </header>
        <StatusPanel variant="strip" />
        <main className="app-main auth-main" aria-busy={busy}>
          {children}
        </main>
      </div>
    </div>
  );
}
