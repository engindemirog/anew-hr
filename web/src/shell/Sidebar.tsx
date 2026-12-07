import { forwardRef } from 'react';
import { useTranslation } from 'react-i18next';
import { NavLink } from 'react-router';
import type { CurrentUser } from '../auth/useAuth';
import { useSystemStatus } from '../system/useSystemStatus';
import { BrandMark } from './BrandMark';
import { seesRecruiting } from '../pages/positionBadges';
import { managesCandidates } from '../pages/candidateApi';
import { BriefcaseIcon, DashboardIcon, EngineIcon, KeyIcon, LanguagesIcon, PersonIcon, ShieldIcon, UsersIcon, WebhookIcon } from './icons';

interface SidebarProps {
  id: string;
  user: CurrentUser;
  /** Called when a destination is chosen, so the narrow menu closes. */
  onNavigate: () => void;
}

/** Spec 0003, AC-1 and AC-2: mark, navigation by role, footer with version and organization. */
export const Sidebar = forwardRef<HTMLDivElement, SidebarProps>(function Sidebar({ id, user, onNavigate }, ref) {
  const { t } = useTranslation();
  const { state } = useSystemStatus();
  const product = state.kind === 'loaded' ? `${t('shell.title')} v${state.value.version}` : t('shell.title');

  return (
    <div id={id} ref={ref} className="sidebar">
      <div className="sidebar-brand">
        <h1 className="app-title">
          <BrandMark />
        </h1>
      </div>
      <nav aria-label={t('nav.label')} className="app-nav">
        <ul>
          <li>
            <NavLink to="/" end onClick={onNavigate}>
              <DashboardIcon />
              {t('nav.home')}
            </NavLink>
          </li>
          {/* HR and Hiring Managers: positions (spec 0008); the server applies the Hiring Manager's row rule. */}
          {seesRecruiting(user.role) && (
            <li>
              <NavLink to="/positions" onClick={onNavigate}>
                <BriefcaseIcon />
                {t('recruiting.nav')}
              </NavLink>
            </li>
          )}
          {/* HR only: candidates (spec 0010, Requirement 8); the server refuses everyone else. */}
          {managesCandidates(user.role) && (
            <li>
              <NavLink to="/candidates" onClick={onNavigate}>
                <PersonIcon />
                {t('candidates.nav')}
              </NavLink>
            </li>
          )}
          {user.role === 'Admin' && (
            <li>
              <NavLink to="/users" onClick={onNavigate}>
                <UsersIcon />
                {t('nav.users')}
              </NavLink>
            </li>
          )}
          {/* Administrators only: the organization's languages (spec 0006, AC-1). */}
          {user.role === 'Admin' && (
            <li>
              <NavLink to="/languages" onClick={onNavigate}>
                <LanguagesIcon />
                {t('nav.languages')}
              </NavLink>
            </li>
          )}
          {/* Administrators only: the organization's engine provider (spec 0013, AC-5). */}
          {user.role === 'Admin' && (
            <li>
              <NavLink to="/engine-provider" onClick={onNavigate}>
                <EngineIcon />
                {t('engineProvider.nav')}
              </NavLink>
            </li>
          )}
          {/* Administrators only: the organization's integration keys (spec 0023, User experience). */}
          {user.role === 'Admin' && (
            <li>
              <NavLink to="/integration-keys" onClick={onNavigate}>
                <KeyIcon />
                {t('integrationKeys.nav')}
              </NavLink>
            </li>
          )}
          {/* Administrators only: the organization's webhook endpoints (spec 0024, User experience). */}
          {user.role === 'Admin' && (
            <li>
              <NavLink to="/webhooks" onClick={onNavigate}>
                <WebhookIcon />
                {t('webhooks.nav')}
              </NavLink>
            </li>
          )}
          {/* Every role: the second factor (spec 0004, Requirement 4). */}
          <li>
            <NavLink to="/security" onClick={onNavigate}>
              <ShieldIcon />
              {t('nav.security')}
            </NavLink>
          </li>
        </ul>
      </nav>
      {/* One text with a line break: product and version, then the organization. */}
      <p className="sidebar-footer">{`${product}\n${user.organizationName}`}</p>
    </div>
  );
});
