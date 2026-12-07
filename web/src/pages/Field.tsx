import { forwardRef, useId } from 'react';
import { useTranslation } from 'react-i18next';

/** Server validation codes the web app knows; any other code shows the generic text. */
const KNOWN_CODES = [
  'validation.required',
  'validation.too-long',
  'validation.email',
  'validation.password-length',
  'validation.email-taken',
  'validation.passwords-differ',
  // Spec 0006: languages and translations.
  'validation.language-tag',
  'validation.language-rtl',
  'validation.language-tag-taken',
  'validation.language-name-too-long',
  // Spec 0013: the engine provider set-up (the server's codes mapped by engineProviderApi).
  'engineProvider.keyRequired',
  'engineProvider.keyTooShort',
  'engineProvider.keyTooLong',
  'engineProvider.keyInvalidCharacters',
  'engineProvider.choiceUnknown',
  // Spec 0023: the create integration key dialog (the server's codes mapped by integrationKeysApi).
  'integrationKeys.dialog.nameRequired',
  'integrationKeys.dialog.nameTooLong',
  'integrationKeys.dialog.nameLineBreak',
  'integrationKeys.dialog.nameTaken',
];

export function errorText(t: (key: string) => string, code: string | undefined): string | undefined {
  if (!code) return undefined;
  return t(KNOWN_CODES.includes(code) ? code : 'validation.invalid');
}

interface FieldProps {
  name: string;
  label: string;
  type?: 'text' | 'email' | 'password';
  autoComplete: string;
  hint?: string;
  /** The server's validation code for this field, if it was refused. */
  error?: string;
  /** Called on every edit: a form clears the field's error then (spec 0013, VERIFY round 1, L-2). */
  onInput?: () => void;
  /** A secret no password manager may offer or keep, such as a provider key (spec 0013, review L-3). */
  secret?: boolean;
}

/** A labelled input whose error is tied to it (aria-invalid + aria-describedby), as AC-10 asks. */
export const Field = forwardRef<HTMLInputElement, FieldProps>(function Field({ name, label, type = 'text', autoComplete, hint, error, onInput, secret = false }, ref) {
  const { t } = useTranslation();
  const id = useId();
  const message = errorText(t, error);
  const describedBy = [hint ? `${id}-hint` : null, message ? `${id}-error` : null].filter(Boolean).join(' ') || undefined;
  return (
    <div className="form-field">
      <label htmlFor={id}>{label}</label>
      <input
        ref={ref}
        id={id}
        name={name}
        type={type}
        autoComplete={autoComplete}
        aria-invalid={message ? true : undefined}
        aria-describedby={describedBy}
        onInput={onInput}
        {...(secret ? { 'data-1p-ignore': '', 'data-lpignore': 'true' } : {})}
      />
      {hint && (
        <p id={`${id}-hint`} className="field-hint">
          {hint}
        </p>
      )}
      {message && (
        <p id={`${id}-error`} className="field-error">
          {message}
        </p>
      )}
    </div>
  );
});
