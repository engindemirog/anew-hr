import { useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../auth/apiClient';
import { ENGINE_CHANGED } from './engineProviderApi';

export type DialogProblem = { kind: 'server' | 'changed'; at: number };

/** A refusal as one of the dialogs shows it: changed meanwhile (with Reload) or a server error. */
export function problemOf(error: unknown, previous: DialogProblem | undefined): DialogProblem {
  return { kind: error instanceof ApiError && error.code === ENGINE_CHANGED ? 'changed' : 'server', at: (previous?.at ?? 0) + 1 };
}

/** Announced and focused; "changed meanwhile" offers Reload (spec 0013, States). */
export function DialogAlert({ problem, serverText, onReload }: { problem: DialogProblem | undefined; serverText: string; onReload: () => void }) {
  const { t } = useTranslation();
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (problem) ref.current?.focus();
  }, [problem]);
  if (!problem) return null;
  return (
    <div role="alert" tabIndex={-1} ref={ref} className="form-message form-message-error" key={problem.at}>
      <p>{problem.kind === 'changed' ? t('engineProvider.changed') : serverText}</p>
      {problem.kind === 'changed' && (
        <button type="button" className="button-secondary" onClick={onReload}>
          {t('engineProvider.reload')}
        </button>
      )}
    </div>
  );
}
