import { useTranslation } from 'react-i18next';

/**
 * "ANEW HR" with an accented "HR", as in the brief's mockups. Screen readers and text queries get
 * the name once, as one text; the split visual is aria-hidden.
 */
export function BrandMark() {
  const { t } = useTranslation();
  return (
    <>
      <span className="visually-hidden">{t('shell.title')}</span>
      <span aria-hidden="true" className="brand-mark">
        ANEW <span className="brand-mark-accent">HR</span>
      </span>
    </>
  );
}
