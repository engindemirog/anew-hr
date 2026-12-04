import { useTranslation } from 'react-i18next';
import type { CurrentUser } from '../auth/useAuth';
import { StatusPanel } from '../system/StatusPanel';

/**
 * Spec 0002, Requirement 4: who is signed in, for which organization, in which role. Spec 0003
 * makes it the Dashboard: the profile and the system status as cards.
 */
export function HomePage({ user }: { user: CurrentUser }) {
  const { t } = useTranslation();
  return (
    <section aria-labelledby="home-heading" className="page home-page">
      <h2 id="home-heading">{t('home.heading', { name: user.fullName })}</h2>
      <div className="card-grid">
        <dl className="profile card">
          <div className="profile-item">
            <dt>{t('home.organization')}</dt>
            <dd className="organization-name">{user.organizationName}</dd>
          </div>
          <div className="profile-item">
            <dt>{t('home.role')}</dt>
            <dd>
              <span className={`role-badge role-badge-${user.role}`}>{t(`roles.${user.role}`)}</span>
            </dd>
          </div>
        </dl>
        <StatusPanel />
      </div>
    </section>
  );
}
