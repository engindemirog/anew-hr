import { forwardRef, useId } from 'react';
import { useTranslation } from 'react-i18next';
import { errorText } from './Field';

interface EngineSelectProps {
  name: string;
  label: string;
  options: Array<{ value: string; label: string }>;
  defaultValue: string;
  /** The text key of the refusal, if the server refused this field. */
  error?: string;
  /** Called when the choice changes: a form clears the field's error then (VERIFY round 1, L-2). */
  onChange?: () => void;
}

/** A labelled list whose error is tied to it, as the set-up's form and its Change model dialog use it (spec 0013). */
export const EngineSelect = forwardRef<HTMLSelectElement, EngineSelectProps>(function EngineSelect({ name, label, options, defaultValue, error, onChange }, ref) {
  const { t } = useTranslation();
  const id = useId();
  const message = errorText(t, error);
  return (
    <div className="form-field">
      <label htmlFor={id}>{label}</label>
      <select ref={ref} id={id} name={name} defaultValue={defaultValue} aria-invalid={message ? true : undefined} aria-describedby={message ? `${id}-error` : undefined} onChange={onChange}>
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
      {message && (
        <p id={`${id}-error`} className="field-error">
          {message}
        </p>
      )}
    </div>
  );
});
