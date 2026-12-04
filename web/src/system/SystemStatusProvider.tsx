import type { ReactNode } from 'react';
import { SystemStatusContext, useSystemStatusRequest } from './useSystemStatus';

/** One status request for the whole app (spec 0003): the status card and the sidebar footer share it. */
export function SystemStatusProvider({ children }: { children: ReactNode }) {
  const status = useSystemStatusRequest();
  return <SystemStatusContext.Provider value={status}>{children}</SystemStatusContext.Provider>;
}
