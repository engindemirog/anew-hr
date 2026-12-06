import type { ApiClient } from '../auth/apiClient';
import { pipelineUrl } from './pipelineApi';

/** Spec 0021: the separators the export accepts, by their exact names. */
export const SEPARATORS = ['Comma', 'Semicolon'] as const;
export type Separator = (typeof SEPARATORS)[number];

export const exportUrl = (positionId: string) => `${pipelineUrl(positionId)}/export`;

/** A spreadsheet application set to Turkish reads `;`; any other language starts with `,` (spec 0021, Clarify). */
export const separatorFor = (language: string): Separator => (language.toLowerCase().split('-')[0] === 'tr' ? 'Semicolon' : 'Comma');

export interface ExportedFile {
  blob: Blob;
  fileName: string;
  rows: number;
  leftOut: number;
}

const count = (headers: Headers, name: string) => {
  const value = Number.parseInt(headers.get(name) ?? '', 10);
  return Number.isFinite(value) && value >= 0 ? value : 0;
};

export const exportApi = {
  /** The position's applications as a masked CSV file; the server records the export before it answers. */
  async exportApplications(api: ApiClient, positionId: string, separator: Separator): Promise<ExportedFile> {
    const { blob, fileName, headers } = await api.requestFile(exportUrl(positionId), { method: 'POST', body: { separator } });
    return { blob, fileName: fileName ?? 'applications.csv', rows: count(headers, 'X-Export-Rows'), leftOut: count(headers, 'X-Export-Left-Out') };
  },
};
