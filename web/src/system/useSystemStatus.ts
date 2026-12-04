import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';

export interface SystemStatus {
  status: 'Healthy' | 'Degraded';
  version: string;
  database: 'Reachable' | 'Unreachable';
}

export type SystemStatusState =
  | { kind: 'loading' }
  | { kind: 'loaded'; value: SystemStatus }
  | { kind: 'error' };

export interface SystemStatusResult {
  state: SystemStatusState;
  retry: () => void;
}

export const SYSTEM_STATUS_URL = '/api/v1/system/status';

/** Set by SystemStatusProvider, so one request feeds the status card and the sidebar's version. */
export const SystemStatusContext = createContext<SystemStatusResult | null>(null);

/** The shared status when a provider is present, else its own request (spec 0001 behaviour). */
export function useSystemStatus(): SystemStatusResult {
  const shared = useContext(SystemStatusContext);
  const own = useSystemStatusRequest(shared === null);
  return shared ?? own;
}

/** Asks once per mount and again on retry; no automatic refresh (spec 0001, out of scope). */
export function useSystemStatusRequest(enabled = true): SystemStatusResult {
  const [state, setState] = useState<SystemStatusState>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    if (!enabled) return;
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
  }, [enabled, attempt]);

  const retry = useCallback(() => {
    setState({ kind: 'loading' });
    setAttempt((value) => value + 1);
  }, []);

  return useMemo(() => ({ state, retry }), [state, retry]);
}
