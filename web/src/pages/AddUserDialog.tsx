import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { useAuth, type Role } from '../auth/useAuth';
import { Dialog } from '../shell/Dialog';
import { errorText, Field } from './Field';
import { SetupLinkPanel } from './SetupLinkPanel';
import { ROLES, USERS_URL, type IssuedSetupLink } from './userBadges';

const FIELDS = ['fullName', 'email', 'role'] as const;
type FieldName = (typeof FIELDS)[number];

/** Users → Add user (spec 0005, Requirement 1): name, e-mail, role; then the setup link, once. */
export function AddUserDialog({ onClose, onAdded }: { onClose: () => void; onAdded: () => void }) {
  const { t } = useTranslation();
  const { api } = useAuth();
  const roleId = useId();
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({});
  const [saving, setSaving] = useState(false);
  const [serverError, setServerError] = useState(0);
  const [issued, setIssued] = useState<{ link: IssuedSetupLink; fullName: string }>();
  const inputs = useRef<Partial<Record<FieldName, HTMLInputElement | HTMLSelectElement | null>>>({});
  const alertRef = useRef<HTMLParagraphElement>(null);

  useEffect(() => {
    if (serverError > 0) alertRef.current?.focus();
  }, [serverError]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const body = { fullName: String(data.get('fullName') ?? ''), email: String(data.get('email') ?? ''), role: String(data.get('role') ?? '') as Role };
    setSaving(true);
    try {
      const link = await api.request<IssuedSetupLink>(USERS_URL, { method: 'POST', body });
      setIssued({ link, fullName: body.fullName.trim() });
      onAdded();
    } catch (error) {
      setSaving(false);
      let next: Partial<Record<FieldName, string>> | undefined;
      if (error instanceof ApiError && error.status === 400) {
        next = Object.fromEntries(FIELDS.filter((f) => error.errors[f]?.length).map((f) => [f, error.errors[f][0]]));
      } else if (error instanceof ApiError && error.code === 'users.email-taken') {
        next = { email: 'validation.email-taken' };
      }
      if (next) {
        setErrors(next);
        const first = FIELDS.find((f) => next[f]);
        if (first) queueMicrotask(() => inputs.current[first]?.focus());
      } else {
        setErrors({});
        setServerError((value) => value + 1);
      }
    }
  }

  if (issued) {
    return (
      <Dialog key="link" title={t('setupLink.heading')} onClose={onClose}>
        <SetupLinkPanel issued={issued.link} fullName={issued.fullName} onDone={onClose} />
      </Dialog>
    );
  }

  const roleError = errorText(t, errors.role);
  return (
    <Dialog key="form" title={t('addUser.heading')} onClose={onClose} busy={saving}>
      {serverError > 0 && (
        <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error">
          {t('addUser.serverError')}
        </p>
      )}
      <form noValidate onSubmit={(event) => void submit(event)} aria-busy={saving} className="dialog-form">
        <Field ref={(el) => { inputs.current.fullName = el; }} name="fullName" label={t('addUser.fullName')} autoComplete="off" error={errors.fullName} />
        <Field ref={(el) => { inputs.current.email = el; }} name="email" type="email" label={t('addUser.email')} autoComplete="off" error={errors.email} />
        <div className="form-field">
          <label htmlFor={roleId}>{t('addUser.role')}</label>
          <select
            ref={(el) => { inputs.current.role = el; }}
            id={roleId}
            name="role"
            defaultValue="Employee"
            aria-invalid={roleError ? true : undefined}
            aria-describedby={roleError ? `${roleId}-error` : undefined}
          >
            {ROLES.map((role) => (
              <option key={role} value={role}>
                {t(`roles.${role}`)}
              </option>
            ))}
          </select>
          {roleError && (
            <p id={`${roleId}-error`} className="field-error">
              {roleError}
            </p>
          )}
        </div>
        <div className="dialog-actions">
          <button type="button" className="button-secondary" onClick={onClose} disabled={saving}>
            {t('dialog.cancel')}
          </button>
          <button type="submit" className="button-primary" disabled={saving} aria-busy={saving || undefined}>
            {saving ? t('addUser.saving') : t('addUser.save')}
          </button>
        </div>
      </form>
    </Dialog>
  );
}
