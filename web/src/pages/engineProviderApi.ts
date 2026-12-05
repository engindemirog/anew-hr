import { ApiError } from '../auth/apiClient';

/** Spec 0013: the organization's engine provider set-up (Administrators only). */
export const ENGINE_PROVIDER_URL = '/api/v1/engine-provider';
export const ENGINE_MODEL_URL = `${ENGINE_PROVIDER_URL}/model`;
export const ENGINE_KEY_URL = `${ENGINE_PROVIDER_URL}/key`;
export const ENGINE_TEST_URL = `${ENGINE_PROVIDER_URL}/test`;
export const engineRemoveUrl = (version: number) => `${ENGINE_PROVIDER_URL}?version=${version}`;

export type EngineProviderName = 'Anthropic';

export type ConnectionTestOutcome = 'Connected' | 'KeyRejected' | 'ModelNotAvailable' | 'Unreachable' | 'RateLimited';

export const CONNECTION_TEST_OUTCOMES: ConnectionTestOutcome[] = ['Connected', 'KeyRejected', 'ModelNotAvailable', 'Unreachable', 'RateLimited'];

export interface EngineProviderChoice {
  provider: EngineProviderName;
  models: string[];
  defaultModel: string;
}

/** The set-up as the server shows it: the key only as its last four characters, never more (S7). */
export interface EngineProviderSetup {
  provider: EngineProviderName;
  model: string;
  keyLastFour: string;
  lastTestOutcome: ConnectionTestOutcome | null;
  lastTestedAt: string | null;
  updatedAt: string;
  version: number;
}

export interface EngineProviderView {
  configured: boolean;
  setup: EngineProviderSetup | null;
  choices: EngineProviderChoice[];
}

export interface ConnectionTestResult {
  outcome: ConnectionTestOutcome;
  testedAt: string;
  /** False when the set-up changed while the test ran: the screen shows the outcome but the card keeps its own. */
  kept: boolean;
}

/** The server's codes for the key field, and the texts the screen shows for them. */
const KEY_ERRORS: Record<string, string> = {
  'validation.required': 'engineProvider.keyRequired',
  'engine-provider.key-too-short': 'engineProvider.keyTooShort',
  'engine-provider.key-too-long': 'engineProvider.keyTooLong',
  'engine-provider.key-invalid-characters': 'engineProvider.keyInvalidCharacters',
};

/** The text key for a refused field; an unknown provider or model (a stale list) reads as "choose again". */
export function engineFieldError(field: 'provider' | 'model' | 'apiKey', code: string | undefined): string | undefined {
  if (!code) return undefined;
  if (field === 'apiKey') return KEY_ERRORS[code] ?? 'validation.invalid';
  return 'engineProvider.choiceUnknown';
}

/** The server's ConflictException codes the set-up answers with. */
export const ENGINE_CHANGED = 'engine-provider.changed';
export const ENGINE_EXISTS = 'engine-provider.exists';
export const ENGINE_NOT_CONFIGURED = 'engine-provider.not-configured';

/**
 * True when the set-up changed or was removed meanwhile: both answer "changed meanwhile" with Reload, since the screen
 * is out of date either way (review round 1, L-4).
 */
export function changedMeanwhile(error: unknown): boolean {
  return error instanceof ApiError && (error.code === ENGINE_CHANGED || error.code === ENGINE_NOT_CONFIGURED);
}
