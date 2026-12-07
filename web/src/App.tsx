import { useTranslation } from 'react-i18next';
import { Navigate, Route, Routes, useLocation, useParams } from 'react-router';
import { useAuth } from './auth/useAuth';
import { ApplicationPage } from './pages/ApplicationPage';
import { CandidateDetailsPage } from './pages/CandidateDetailsPage';
import { CandidateSummaryPage } from './pages/CandidateSummaryPage';
import { CandidateFormPage } from './pages/CandidateFormPage';
import { CandidatesPage } from './pages/CandidatesPage';
import { CodePage } from './pages/CodePage';
import { EnrolPage } from './pages/EnrolPage';
import { HomePage } from './pages/HomePage';
import { LanguagesPage } from './pages/LanguagesPage';
import { PipelinePage } from './pages/PipelinePage';
import { ComparisonPage } from './pages/ComparisonPage';
import { PositionDetailsPage } from './pages/PositionDetailsPage';
import { PositionFormPage } from './pages/PositionFormPage';
import { PositionsPage } from './pages/PositionsPage';
import { RecoveryCodesPage } from './pages/RecoveryCodesPage';
import { ScorecardPage } from './pages/ScorecardPage';
import { SecurityPage } from './pages/SecurityPage';
import { SetPasswordPage } from './pages/SetPasswordPage';
import { SetupPage } from './pages/SetupPage';
import { SignedInLinkNotice } from './pages/SignedInLinkNotice';
import { SignInPage } from './pages/SignInPage';
import { TranslatePage } from './pages/TranslatePage';
import { UserDetailsPage } from './pages/UserDetailsPage';
import { UsersPage } from './pages/UsersPage';
import { EngineProviderPage } from './pages/EngineProviderPage';
import { IntegrationKeysPage } from './pages/IntegrationKeysPage';
import { WebhookDeliveriesPage } from './pages/WebhookDeliveriesPage';
import { WebhooksPage } from './pages/WebhooksPage';
import { AuthLayout } from './shell/AuthLayout';
import { AppFrame } from './shell/AppFrame';
import { LanguagesProvider } from './i18n/LanguagesProvider';
import { SystemStatusProvider } from './system/SystemStatusProvider';

/**
 * The shell (spec 0001) with the screens of specs 0002, 0004 and 0005 (the second-factor steps and
 * Set your password in the centred card; My security, Users and User details in the frame) and spec 0006 (Languages and
 * the translation screen, in the frame), in the visual frame of spec 0003: Setup and
 * Sign in in the centred card, every signed-in screen in the sidebar + top bar frame. One system
 * status request serves the status card and the sidebar's version.
 */
export function App() {
  const { state } = useAuth();
  const { pathname } = useLocation();

  return (
    <SystemStatusProvider>
      <LanguagesProvider>
      {state.kind === 'signed-in' && pathname === '/set-password' ? (
        // A setup link opened while signed in: the centred card says so and keeps the link (L-3).
        <AuthLayout busy={false}>
          <SignedInLinkNotice fullName={state.user.fullName} />
        </AuthLayout>
      ) : state.kind === 'signed-in' ? (
        <AppFrame user={state.user}>
          <Screens />
        </AppFrame>
      ) : (
        <AuthLayout busy={state.kind === 'checking'}>
          <Screens />
        </AuthLayout>
      )}
      </LanguagesProvider>
    </SystemStatusProvider>
  );
}

function Screens() {
  const { t } = useTranslation();
  const { state, retry } = useAuth();

  switch (state.kind) {
    case 'checking':
      return (
        // Not a live region: the system status panel above is the page's status (spec 0001, AC-6).
        <p className="app-checking">{t('app.checking')}</p>
      );
    case 'unavailable':
      return (
        <div className="app-unavailable">
          <p role="alert">{t('app.unavailable')}</p>
          <button type="button" onClick={retry}>
            {t('app.retry')}
          </button>
        </div>
      );
    case 'setup-required':
      return (
        <Routes>
          <Route path="/setup" element={<SetupPage />} />
          <Route path="*" element={<Navigate to="/setup" replace />} />
        </Routes>
      );
    case 'signed-out':
      return (
        <Routes>
          <Route path="/sign-in" element={<SignInPage notice={state.notice} />} />
          <Route path="/set-password" element={<SetPasswordPage />} />
          <Route path="*" element={<Navigate to="/sign-in" replace />} />
        </Routes>
      );
    case 'second-factor':
      return (
        <Routes>
          <Route path="/sign-in/code" element={<CodePage />} />
          <Route path="*" element={<Navigate to="/sign-in/code" replace />} />
        </Routes>
      );
    case 'enrolment':
      return (
        <Routes>
          <Route path="/sign-in/enrol" element={<EnrolPage />} />
          <Route path="*" element={<Navigate to="/sign-in/enrol" replace />} />
        </Routes>
      );
    case 'recovery-codes':
      return (
        <Routes>
          <Route path="/sign-in/recovery-codes" element={<RecoveryCodesPage codes={state.codes} />} />
          <Route path="*" element={<Navigate to="/sign-in/recovery-codes" replace />} />
        </Routes>
      );
    case 'signed-in':
      return (
        <Routes>
          <Route path="/" element={<HomePage user={state.user} />} />
          <Route path="/users" element={<UsersPage organizationName={state.user.organizationName} />} />
          <Route path="/users/:id" element={<UserDetailsPage />} />
          <Route path="/languages" element={<LanguagesPage organizationName={state.user.organizationName} />} />
          <Route path="/languages/:tag" element={<TranslatePage />} />
          <Route path="/engine-provider" element={<EngineProviderPage />} />
          <Route path="/integration-keys" element={<IntegrationKeysPage organizationName={state.user.organizationName} />} />
          <Route path="/webhooks" element={<WebhooksPage organizationName={state.user.organizationName} />} />
          <Route path="/webhooks/:id/deliveries" element={<WebhookDeliveriesPage />} />
          <Route path="/security" element={<SecurityPage />} />
          <Route path="/positions" element={<PositionsPage organizationName={state.user.organizationName} role={state.user.role} />} />
          <Route path="/positions/new" element={<PositionFormPage />} />
          <Route path="/positions/:id" element={<PositionDetailsPage role={state.user.role} />} />
          <Route path="/positions/:id/edit" element={<PositionFormPage />} />
          <Route path="/positions/:id/pipeline" element={<PipelinePage role={state.user.role} />} />
          <Route path="/positions/:id/compare" element={<ComparisonPage />} />
          <Route path="/candidates" element={<CandidatesPage organizationName={state.user.organizationName} />} />
          <Route path="/candidates/new" element={<CandidateFormPage role={state.user.role} />} />
          <Route path="/candidates/:id" element={<CandidateDetailsPage />} />
          <Route path="/applications/:id" element={<ApplicationPage role={state.user.role} />} />
          <Route path="/applications/:id/summary" element={<CandidateSummaryPage />} />
          <Route path="/applications/:id/scorecard" element={<ScorecardRoute />} />
          <Route path="/applications/:id/scorecards/:scorecardId" element={<ScorecardRoute />} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      );
  }
}

/**
 * The interview scorecard (spec 0018): the form under its application, or a submitted scorecard read-only. Keyed by its
 * ids, since a route element stays mounted when only its parameters change (Known traps).
 */
function ScorecardRoute() {
  const { id = '', scorecardId } = useParams();
  return <ScorecardPage key={`${id}/${scorecardId ?? ''}`} applicationId={id} scorecardId={scorecardId} />;
}
