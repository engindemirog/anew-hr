import { createContext, useContext } from 'react';
import type { ApiClient } from './apiClient';

export type Role = 'Admin' | 'HrManager' | 'HrSpecialist' | 'HiringManager' | 'Employee';

export interface CurrentUser {
  fullName: string;
  email: string;
  role: Role;
  organizationName: string;
  /** The language they see: their own choice, else the organization's default (spec 0006, AC-7). */
  language?: string;
  /** Whether `language` is their own choice; if not, the browser's stored choice is adopted at sign-in (plan 0006, A-19). */
  languageChosen?: boolean;
}

/**
 * Why the Sign in screen shows a message: the organization was just set up, the session ended, or an
 * invited person just set their password (spec 0005).
 */
export type SignInNotice = 'setup-done' | 'session-ended' | 'account-ready' | undefined;

/** A code step answer: a one-time code from the app, or one recovery code (spec 0004). */
export type SecondFactorAnswer = { code: string } | { recoveryCode: string };

/** What confirming an enrolment returns: the recovery codes, once; and the session, if a sign-in was waiting for it. */
export interface EnrolmentConfirmed {
  recoveryCodes: string[];
  accessToken?: string | null;
}

/**
 * After the password, a sign-in may still wait for its code ('second-factor') or for the enrolment
 * of a mandatory role ('enrolment'), whose recovery codes are shown before Home (spec 0004). The
 * pending access token lives in memory only, so a reload goes back to Sign in.
 */
export type AuthState =
  | { kind: 'checking' }
  | { kind: 'unavailable' }
  | { kind: 'setup-required' }
  | { kind: 'signed-out'; notice: SignInNotice }
  | { kind: 'second-factor' }
  | { kind: 'enrolment' }
  | { kind: 'recovery-codes'; codes: string[] }
  | { kind: 'signed-in'; user: CurrentUser };

export interface Auth {
  state: AuthState;
  api: ApiClient;
  signIn(email: string, password: string): Promise<void>;
  /** Completes a sign-in waiting for its code; throws the API's refusal. */
  verifySecondFactor(answer: SecondFactorAnswer): Promise<void>;
  /** The enrolment of a waiting sign-in is confirmed: its recovery codes are shown next. */
  enrolmentConfirmed(confirmed: EnrolmentConfirmed): void;
  /** The person confirmed the recovery codes are saved: on to Home. */
  recoveryCodesSaved(): Promise<void>;
  signOut(): Promise<void>;
  setupCompleted(): void;
  /** An invited person set their password through their setup link: on to Sign in (spec 0005). */
  accountReady(): void;
  retry(): void;
}

export const AuthContext = createContext<Auth | null>(null);

export function useAuth(): Auth {
  const auth = useContext(AuthContext);
  if (!auth) throw new Error('useAuth outside AuthProvider');
  return auth;
}
