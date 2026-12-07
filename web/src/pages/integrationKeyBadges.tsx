import { useTranslation } from 'react-i18next';
import type { IntegrationKeyStatus } from './integrationKeysApi';

/** A key's status as the brief's pill: Active green, Expired grey, Revoked red; the word is always shown. */
export function IntegrationKeyStatusBadge({ status }: { status: IntegrationKeyStatus }) {
  const { t } = useTranslation();
  return <span className={`status-badge integration-key-status-${status}`}>{t(`integrationKeys.status.${status}`)}</span>;
}
