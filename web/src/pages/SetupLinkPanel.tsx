import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { setupLinkOf, type IssuedSetupLink } from './userBadges';

/**
 * The setup link, shown this once (spec 0005, AC-1, AC-11): selectable, copyable from the keyboard,
 * the copy announced. It lives only in this panel's memory; closing it forgets the link.
 */
export function SetupLinkPanel({ issued, fullName, onDone }: { issued: IssuedSetupLink; fullName: string; onDone: () => void }) {
  const { t, i18n } = useTranslation();
  const id = useId();
  const [copied, setCopied] = useState<'yes' | 'no'>();
  const link = setupLinkOf(issued.token);
  const validUntil = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(issued.validUntil));

  async function copy() {
    try {
      await navigator.clipboard.writeText(link);
      setCopied('yes');
    } catch {
      setCopied('no');
    }
  }

  return (
    <div className="setup-link-panel">
      <p>{t('setupLink.intro', { name: fullName })}</p>
      <div className="form-field">
        <label htmlFor={id}>{t('setupLink.label')}</label>
        <input id={id} readOnly value={link} className="setup-link-value" aria-describedby={`${id}-hint`} onFocus={(event) => event.currentTarget.select()} />
        <p id={`${id}-hint`} className="field-hint">
          {t('setupLink.hint', { validUntil })}
        </p>
      </div>
      <div className="dialog-actions">
        <button type="button" className="button-secondary" data-autofocus onClick={() => void copy()}>
          {t('setupLink.copy')}
        </button>
        <button type="button" className="button-primary" onClick={onDone}>
          {t('setupLink.done')}
        </button>
      </div>
      <p role="status" className="copy-status">
        {copied === 'yes' ? t('setupLink.copied') : copied === 'no' ? t('setupLink.copyFailed') : ''}
      </p>
    </div>
  );
}
