import { ApiError, type ApiClient } from '../auth/apiClient';

/** Spec 0022: the seven column keys of an import file, in the order the dialog lists them. */
export const IMPORT_COLUMNS = ['full_name', 'email', 'phone', 'source', 'consent_status', 'consent_date', 'retention_end'] as const;
export type ImportColumn = (typeof IMPORT_COLUMNS)[number];

/** The largest file the server reads (1 MB); the dialog refuses a larger one before sending it. */
export const IMPORT_MAX_BYTES = 1024 * 1024;

/** Why a row was refused, by the server's reason name (spec 0022, AC-2 and AC-3). */
export const IMPORT_REASONS = [
  'FieldCount', 'Character', 'Formula', 'Required', 'TooLong', 'Email', 'ContactRequired', 'Phone', 'Source', 'ConsentStatus',
  'Date', 'DateFuture', 'DateTooOld', 'DateNotAllowed', 'RetentionTooSoon', 'RetentionTooLate', 'DuplicateInFile', 'OnFile',
] as const;
export type ImportReason = (typeof IMPORT_REASONS)[number];

/** Why the whole file or request was refused: the server's code without its `import.` prefix, and spec 0010's not-open. */
export const IMPORT_FILE_REFUSALS = [
  'empty', 'too-large', 'not-utf8', 'separator', 'headings', 'damaged', 'form-unreadable', 'field-too-long', 'no-rows', 'too-many-rows',
  'too-many-applications', 'not-confirmed', 'position-not-open', 'not-found',
] as const;
export type ImportFileRefusal = (typeof IMPORT_FILE_REFUSALS)[number];

/** One refused row and column; never a value of the file. A refusal of the whole row has no column. */
export interface ImportRowRefusal {
  row: number;
  column: ImportColumn | null;
  reason: ImportReason;
}

export type ImportRefusal =
  | { kind: 'rows'; refused: ImportRowRefusal[]; more: number }
  | { kind: 'file'; code: ImportFileRefusal; row?: number; placesLeft?: number }
  | { kind: 'forbidden' }
  | { kind: 'error' };

export const importUrl = (positionId: string) => `/api/v1/positions/${encodeURIComponent(positionId)}/candidate-imports`;

const isColumn = (value: unknown): value is ImportColumn => IMPORT_COLUMNS.includes(value as ImportColumn);
const isReason = (value: unknown): value is ImportReason => IMPORT_REASONS.includes(value as ImportReason);
const isFileRefusal = (value: string): value is ImportFileRefusal => IMPORT_FILE_REFUSALS.includes(value as ImportFileRefusal);
const count = (value: unknown) => (typeof value === 'number' && Number.isInteger(value) && value >= 0 ? value : undefined);

/** What a failed import means for the dialog: the server's answer read by its code only. */
export function importRefusalOf(error: unknown): ImportRefusal {
  if (!(error instanceof ApiError)) return { kind: 'error' };
  if (error.status === 403) return { kind: 'forbidden' };
  if (error.status === 404) return { kind: 'file', code: 'not-found' };
  if (error.code === 'applications.position-not-open') return { kind: 'file', code: 'position-not-open' };
  if (error.code === 'import.rows-refused' && Array.isArray(error.body.refused)) {
    const refused = (error.body.refused as Array<Record<string, unknown>>)
      .filter((r) => count(r.row) !== undefined && isReason(r.code) && (r.column === null || isColumn(r.column)))
      .map((r) => ({ row: r.row as number, column: (r.column as ImportColumn | null) ?? null, reason: r.code as ImportReason }));
    if (refused.length > 0) return { kind: 'rows', refused, more: count(error.body.more) ?? 0 };
  }
  const code = error.code?.startsWith('import.') ? error.code.slice('import.'.length) : undefined;
  if (code && isFileRefusal(code)) return { kind: 'file', code, row: count(error.body.row), placesLeft: count(error.body.placesLeft) };
  return { kind: 'error' };
}

export const importApi = {
  /** Sends the file and the confirmation; the server creates every row or nothing. Answers how many were created. */
  async importCandidates(api: ApiClient, positionId: string, file: File, confirmed: boolean): Promise<number> {
    const body = new FormData();
    body.append('file', file);
    body.append('confirmed', confirmed ? 'true' : 'false');
    const answer = await api.request<{ created: number }>(importUrl(positionId), { method: 'POST', body });
    return answer.created;
  },
};
