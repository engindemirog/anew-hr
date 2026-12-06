import { useTranslation } from 'react-i18next';
import type { CvTextState } from './cvApi';

/** Text read green, No text found amber; the words are always shown, never colour alone (spec 0015, Design reference). */
export function CvTextBadge({ state }: { state: CvTextState }) {
  const { t } = useTranslation();
  return <span className={`status-badge cv-text-${state}`}>{t(`cv.textState.${state}`)}</span>;
}
