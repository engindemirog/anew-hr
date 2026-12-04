import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/useAuth';

/**
 * A setup link opened while someone is signed in (spec 0005, review round 1, L-3): the link is for
 * the invited person, so this says who is signed in and offers to sign out. The address, with the
 * link's secret in its fragment, stays as it is, so Set your password opens after signing out.
 */
export function SignedInLinkNotice({ fullName }: { fullName: string }) {
  const { t } = useTranslation();
  const { signOut } = useAuth();
  const [failed, setFailed] = useState(false);

  async function onSignOut() {
    setFailed(false);
    try {
      await signOut();
    } catch {
      setFailed(true);
    }
  }

  return (
    <section aria-labelledby="set-password-heading" className="page set-password-page">
      <h2 id="set-password-heading">{t('setPassword.heading')}</h2>
      <p role="status" className="page-intro">
        {t('setPassword.signedIn', { name: fullName })}
      </p>
      {failed && (
        <p role="alert" className="form-message form-message-error">
          {t('session.signOutFailed')}
        </p>
      )}
      <button type="button" className="button-primary" onClick={() => void onSignOut()}>
        {t('session.signOut')}
      </button>
    </section>
  );
}
