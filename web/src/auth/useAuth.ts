import { createContext, useContext } from 'react';
import type { ApiClient } from './apiClient';

export type Role = 'Admin' | 'HrManager' | 'HrSpecialist' | 'HiringManager' | 'Employee';

export interface CurrentUser {
  fullName: string;
  email: string;
  role: Role;
  organizationName: string;
}

/** Why the Sign in screen shows a message: the organization was just set up, or the session ended. */
export type SignInNotice = 'setup-done' | 'session-ended' | undefined;

export type AuthState =
  | { kind: 'checking' }
  | { kind: 'unavailable' }
  | { kind: 'setup-required' }
  | { kind: 'signed-out'; notice: SignInNotice }
  | { kind: 'signed-in'; user: CurrentUser };

export interface Auth {
  state: AuthState;
  api: ApiClient;
  signIn(email: string, password: string): Promise<void>;
  signOut(): Promise<void>;
  setupCompleted(): void;
  retry(): void;
}

export const AuthContext = createContext<Auth | null>(null);

export function useAuth(): Auth {
  const auth = useContext(AuthContext);
  if (!auth) throw new Error('useAuth outside AuthProvider');
  return auth;
}
