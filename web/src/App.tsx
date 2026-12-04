import { useTranslation } from 'react-i18next';
import { LanguageSwitch } from './shell/LanguageSwitch';
import { StatusPanel } from './system/StatusPanel';

export function App() {
  const { t } = useTranslation();
  return (
    <div className="app-shell">
      <header>
        <h1>{t('shell.title')}</h1>
        <p>{t('shell.tagline')}</p>
        <LanguageSwitch />
      </header>
      <main>
        <StatusPanel />
      </main>
    </div>
  );
}
