import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate, useParams } from 'react-router';
import { ApiError } from '../auth/apiClient';
import { useAuth } from '../auth/useAuth';
import { HIRING_MANAGERS_URL, POSITIONS_URL, type PositionDetails, type PositionListItem, type StaffMember } from './positionBadges';

type FieldName = 'title' | 'unit' | 'hiringManagerId' | 'postingText';
const FIELD_ORDER: FieldName[] = ['title', 'unit', 'hiringManagerId', 'postingText'];

/** Each field's text for a server validation code (spec 0008, Requirement 2); any other code is "not valid". */
const FIELD_TEXTS: Record<string, Partial<Record<FieldName, string>>> = {
  'validation.required': { title: 'positionForm.required', unit: 'positionForm.required' },
  'validation.too-long': { title: 'positionForm.titleTooLong', unit: 'positionForm.unitTooLong', postingText: 'positionForm.postingTextTooLong' },
  'positions.hiring-manager-invalid': { hiringManagerId: 'positionForm.hiringManagerInvalid' },
};

interface Values {
  title: string;
  unit: string;
  hiringManagerId: string;
  postingText: string;
}

const EMPTY: Values = { title: '', unit: '', hiringManagerId: '', postingText: '' };

type FormState =
  | { kind: 'loading' }
  | { kind: 'ready'; hiringManagers: StaffMember[]; units: string[]; position?: PositionDetails }
  | { kind: 'error' }
  | { kind: 'forbidden' }
  | { kind: 'not-found' }
  | { kind: 'not-draft' };

type Message = { kind: 'changed' | 'notDraft' | 'serverError'; at: number };

/** The units already used, once each, sorted: suggestions for the Unit field (plan 0008, amendment: derived from the list). */
const unitsOf = (positions: PositionListItem[]) => [...new Set(positions.map((p) => p.unit))].sort((a, b) => a.localeCompare(b));

/**
 * Recruiting → New position and Edit (spec 0008, Requirements 1–3 and 5): title, unit (with the units
 * already in use), hiring manager (active ones, or None) and the posting text, kept as written. An edit
 * sends the version it was loaded with.
 */
export function PositionFormPage() {
  const { t } = useTranslation();
  const { api } = useAuth();
  const navigate = useNavigate();
  const { id } = useParams();
  const [state, setState] = useState<FormState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const [values, setValues] = useState<Values>(EMPTY);
  const [errors, setErrors] = useState<Partial<Record<FieldName, string>>>({});
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<Message>();
  const alertRef = useRef<HTMLParagraphElement>(null);
  const focusFirstError = useRef(false);
  const ids = { title: useId(), unit: useId(), hiringManagerId: useId(), postingText: useId(), units: useId() };

  useEffect(() => {
    let current = true;
    const position = id ? api.request<PositionDetails>(`${POSITIONS_URL}/${encodeURIComponent(id)}`) : Promise.resolve(undefined);
    // Suggestions only: a list that does not load leaves the field free to type.
    const units = api
      .request<{ positions: PositionListItem[] }>(POSITIONS_URL)
      .then((body) => unitsOf(body.positions))
      .catch(() => []);
    Promise.all([api.request<{ hiringManagers: StaffMember[] }>(HIRING_MANAGERS_URL), position, units])
      .then(([managers, loaded, unitList]) => {
        if (!current) return;
        if (loaded && loaded.status !== 'Draft') {
          setState({ kind: 'not-draft' });
          return;
        }
        setState({ kind: 'ready', hiringManagers: managers.hiringManagers, units: unitList, position: loaded });
        setValues(
          loaded ? { title: loaded.title, unit: loaded.unit, hiringManagerId: loaded.hiringManager?.id ?? '', postingText: loaded.postingText } : EMPTY,
        );
        setErrors({});
        setMessage(undefined);
      })
      .catch((error: unknown) => {
        if (!current) return;
        if (error instanceof ApiError && error.status === 403) setState({ kind: 'forbidden' });
        else if (error instanceof ApiError && error.status === 404) setState({ kind: 'not-found' });
        else setState({ kind: 'error' });
      });
    return () => {
      current = false;
    };
  }, [api, id, attempt]);

  useEffect(() => {
    if (message) alertRef.current?.focus();
  }, [message]);

  useEffect(() => {
    if (!focusFirstError.current) return;
    focusFirstError.current = false;
    const first = FIELD_ORDER.find((name) => errors[name]);
    if (first) document.querySelector<HTMLElement>(`.position-form [name="${first}"]`)?.focus();
  }, [errors]);

  const reload = () => setAttempt((value) => value + 1);

  function refused(error: unknown) {
    const code = error instanceof ApiError ? error.code : undefined;
    if (error instanceof ApiError && error.status === 400 && Object.keys(error.errors).length > 0) {
      const found: Partial<Record<FieldName, string>> = {};
      for (const name of FIELD_ORDER) {
        const fieldCode = error.errors[name]?.[0];
        if (fieldCode) found[name] = FIELD_TEXTS[fieldCode]?.[name] ?? 'positionForm.invalid';
      }
      focusFirstError.current = true;
      setErrors(found);
      setMessage(undefined);
    } else if (code === 'positions.hiring-manager-invalid') {
      focusFirstError.current = true;
      setErrors({ hiringManagerId: 'positionForm.hiringManagerInvalid' });
      setMessage(undefined);
    } else if (code === 'positions.changed') {
      setMessage({ kind: 'changed', at: Date.now() });
    } else if (code === 'positions.not-draft') {
      setMessage({ kind: 'notDraft', at: Date.now() });
    } else if (code === 'not-found') {
      setState({ kind: 'not-found' });
    } else {
      setMessage({ kind: 'serverError', at: Date.now() });
    }
  }

  async function save(event: FormEvent, editing: PositionDetails | undefined) {
    event.preventDefault();
    setSaving(true);
    const body = { title: values.title, unit: values.unit, hiringManagerId: values.hiringManagerId || null, postingText: values.postingText };
    try {
      if (editing) {
        await api.request(`${POSITIONS_URL}/${encodeURIComponent(editing.id)}`, { method: 'PUT', body: { ...body, version: editing.version } });
        navigate(`/positions/${editing.id}`);
      } else {
        const created = await api.request<{ id: string }>(POSITIONS_URL, { method: 'POST', body });
        navigate(`/positions/${created.id}`);
      }
    } catch (error) {
      refused(error);
      setSaving(false);
    }
  }

  const editing = state.kind === 'ready' ? state.position : undefined;
  const heading = !id ? t('positionForm.newHeading') : editing ? t('positionForm.editHeading', { businessId: editing.businessId }) : t('positionDetails.heading');
  const set = (name: FieldName) => (event: { target: { value: string } }) => setValues((previous) => ({ ...previous, [name]: event.target.value }));
  const describedBy = (name: FieldName, hint: boolean) => [hint ? `${ids[name]}-hint` : null, errors[name] ? `${ids[name]}-error` : null].filter(Boolean).join(' ') || undefined;
  const control = (name: FieldName) => ({
    id: ids[name],
    name,
    value: values[name],
    onChange: set(name),
    'aria-invalid': errors[name] ? true : undefined,
  });

  return (
    <section aria-labelledby="position-form-heading" className="page position-form-page">
      <p className="back-link">
        <Link to={id ? `/positions/${id}` : '/positions'}>{id ? t('positionForm.backToPosition') : t('positionForm.back')}</Link>
      </p>
      <h2 id="position-form-heading">{heading}</h2>
      <div role="status" aria-live="polite" className="page-status" data-state={state.kind}>
        {state.kind === 'loading' && <p className="state-card">{t('positionForm.loading')}</p>}
        {state.kind === 'error' && <p className="state-card state-card-error">{t('positionForm.error')}</p>}
        {state.kind === 'forbidden' && <p className="no-permission state-card state-card-tinted">{t('positionForm.noPermission')}</p>}
        {state.kind === 'not-found' && <p className="state-card state-card-tinted">{t('positionForm.notFound')}</p>}
        {state.kind === 'not-draft' && <p className="state-card state-card-tinted">{t('positionForm.notDraft')}</p>}
      </div>
      {state.kind === 'error' && (
        <button
          type="button"
          onClick={() => {
            setState({ kind: 'loading' });
            reload();
          }}
        >
          {t('positionForm.retry')}
        </button>
      )}
      {message && (
        <div className="form-message-row">
          <p role="alert" tabIndex={-1} ref={alertRef} className="form-message form-message-error" key={message.at}>
            {t(`positionForm.${message.kind}`)}
          </p>
          {message.kind === 'changed' && (
            <button type="button" className="button-secondary" onClick={reload}>
              {t('positionForm.reload')}
            </button>
          )}
        </div>
      )}
      {state.kind === 'ready' && (
        <form className="card form-card position-form" noValidate onSubmit={(event) => void save(event, editing)}>
          <FormField id={ids.title} label={t('positionForm.title')} error={errors.title && t(errors.title)}>
            <input {...control('title')} type="text" autoComplete="off" aria-describedby={describedBy('title', false)} />
          </FormField>
          <FormField id={ids.unit} label={t('positionForm.unit')} hint={t('positionForm.unitHint')} error={errors.unit && t(errors.unit)}>
            <input {...control('unit')} type="text" autoComplete="off" list={ids.units} aria-describedby={describedBy('unit', true)} />
          </FormField>
          <datalist id={ids.units}>
            {state.units.map((unit) => (
              <option key={unit} value={unit} />
            ))}
          </datalist>
          <FormField
            id={ids.hiringManagerId}
            label={t('positionForm.hiringManager')}
            hint={t('positionForm.hiringManagerHint')}
            error={errors.hiringManagerId && t(errors.hiringManagerId)}
          >
            <select {...control('hiringManagerId')} aria-describedby={describedBy('hiringManagerId', true)}>
              <option value="">{t('positionForm.hiringManagerNone')}</option>
              {state.hiringManagers.map((manager) => (
                <option key={manager.id} value={manager.id}>
                  {manager.fullName}
                </option>
              ))}
              {/* A named hiring manager who left the role stays named until someone picks another (spec 0008, Clarify). */}
              {editing?.hiringManager && !state.hiringManagers.some((manager) => manager.id === editing.hiringManager?.id) && (
                <option value={editing.hiringManager.id}>{t('positionForm.formerHiringManager', { name: editing.hiringManager.fullName })}</option>
              )}
            </select>
          </FormField>
          <FormField id={ids.postingText} label={t('positionForm.postingText')} hint={t('positionForm.postingTextHint')} error={errors.postingText && t(errors.postingText)}>
            <textarea {...control('postingText')} rows={12} aria-describedby={describedBy('postingText', true)} />
          </FormField>
          <div className="form-actions">
            <Link to={id ? `/positions/${id}` : '/positions'} className="button-secondary">
              {t('positionForm.cancel')}
            </Link>
            <button type="submit" className="button-primary button-inline" disabled={saving} aria-busy={saving || undefined}>
              {saving ? t('positionForm.saving') : editing ? t('positionForm.save') : t('positionForm.saveDraft')}
            </button>
          </div>
        </form>
      )}
    </section>
  );
}

/** A label, the control, its hint and its error; the control carries the ids (aria-describedby), as Field does (spec 0002, AC-10). */
function FormField({ id, label, hint, error, children }: { id: string; label: string; hint?: string; error?: string; children: ReactNode }) {
  return (
    <div className="form-field">
      <label htmlFor={id}>{label}</label>
      {children}
      {hint && (
        <p id={`${id}-hint`} className="field-hint">
          {hint}
        </p>
      )}
      {error && (
        <p id={`${id}-error`} className="field-error">
          {error}
        </p>
      )}
    </div>
  );
}
