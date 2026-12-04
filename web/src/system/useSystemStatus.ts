import { useCallback, useEffect, useState } from 'react';

export interface SystemStatus {
  status: 'Healthy' | 'Degraded';
  version: string;
  database: 'Reachable' | 'Unreachable';
}

export type SystemStatusState =
  | { kind: 'loading' }
  | { kind: 'loaded'; value: SystemStatus }
  | { kind: 'error' };

export const SYSTEM_STATUS_URL = '/api/v1/system/status';

/** Asks once per mount and again on retry; no automatic refresh (spec 0001, out of scope). */
export function useSystemStatus(): { state: SystemStatusState; retry: () => void } {
  const [state, setState] = useState<SystemStatusState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    fetch(SYSTEM_STATUS_URL, { signal: controller.signal, headers: { Accept: 'application/json' } })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error(`status ${response.status}`);
        }
        setState({ kind: 'loaded', value: (await response.json()) as SystemStatus });
      })
      .catch(() => {
        if (!controller.signal.aborted) {
          setState({ kind: 'error' });
        }
      });
    return () => controller.abort();
  }, [attempt]);

  const retry = useCallback(() => {
    setState({ kind: 'loading' });
    setAttempt((value) => value + 1);
  }, []);

  return { state, retry };
}
