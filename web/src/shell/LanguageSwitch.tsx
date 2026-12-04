import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { BUILT_IN_LANGUAGES, useLanguages } from '../i18n/useLanguages';

/**
 * Every language the organization offers (spec 0006, AC-9). Two keep the buttons of spec 0001; three
 * or more become a labelled list, each language in its own name. The selected one is pressed (bold and
 * filled) or shown in the list itself: never colour alone.
 */
export function LanguageSwitch() {
  const { t, i18n } = useTranslation();
  const offered = useLanguages();
  const languages = offered?.languages ?? BUILT_IN_LANGUAGES;
  const select = (tag: string) => void (offered ? offered.select(tag) : i18n.changeLanguage(tag));
  const selectId = useId();
  // A built-in's name is the product's own text (spec 0001); an added language's is the organization's.
  const nameOf = (tag: string, name: string) => (tag === 'en' || tag === 'tr' ? t(`shell.language.${tag}`) : name);

  if (languages.length <= 2) {
    return (
      <div role="group" aria-label={t('shell.language.label')} className="language-switch">
        {languages.map(({ tag, name }) => (
          <button key={tag} type="button" lang={tag} aria-pressed={i18n.resolvedLanguage === tag || i18n.language === tag} onClick={() => select(tag)}>
            {nameOf(tag, name)}
          </button>
        ))}
      </div>
    );
  }

  const current = languages.some(({ tag }) => tag === i18n.language) ? i18n.language : (languages.find((l) => l.isDefault)?.tag ?? 'en');
  return (
    <div className="language-select">
      <label htmlFor={selectId} className="visually-hidden">
        {t('shell.language.label')}
      </label>
      <select id={selectId} value={current} onChange={(event) => select(event.target.value)}>
        {languages.map(({ tag, name }) => (
          <option key={tag} value={tag} lang={tag}>
            {nameOf(tag, name)}
          </option>
        ))}
      </select>
    </div>
  );
}
