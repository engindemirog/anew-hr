import { forwardRef } from 'react';
import { useTranslation } from 'react-i18next';
import { CodeField } from './CodePage';

/** The authenticator code field of the webhook dialogs (spec 0004's field), with the webhook texts. */
export const WebhookCodeField = forwardRef<HTMLInputElement, { invalid: boolean }>(function WebhookCodeField({ invalid }, ref) {
  const { t } = useTranslation();
  return <CodeField ref={ref} label={t('webhooks.dialog.code')} hint={t('webhooks.dialog.codeHint')} invalid={invalid} />;
});
