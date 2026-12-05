import type { ApiClient } from '../auth/apiClient';
import { candidateUrl } from './candidateApi';

export type CvFormat = 'Pdf' | 'Docx';
export type CvTextState = 'TextRead' | 'NoTextFound';
/** What a Hiring Manager and HR see on the Application screen (spec 0015, Evidence row). */
export type CvEvidenceState = 'None' | CvTextState;

/** A candidate's CV as its card shows it (spec 0015, Requirement 5): never a file name, never text. */
export interface CvView {
  cvId: string;
  format: CvFormat;
  sizeBytes: number;
  /** PDF only. */
  pageCount: number | null;
  uploadedAt: string;
  uploadedByName: string;
  textState: CvTextState;
}

/**
 * The CV card's answer: after the retention end only the CV's id (for Remove) and nothing else of it
 * (spec 0015, Requirement 6).
 */
export interface CandidateCv {
  candidateId: string;
  retentionEnded: boolean;
  cvId: string | null;
  cv: CvView | null;
}

/** The masked evidence text: one section per PDF page, one for a DOCX. */
export interface CvEvidenceText {
  cvId: string;
  format: CvFormat;
  sections: Array<{ number: number; text: string }>;
}

/** The largest CV file (spec 0015, AC-2): a larger one is refused before it is sent, so no body over the server's limit is ever sent. */
export const CV_MAX_BYTES = 5 * 1024 * 1024;

/** What the file buttons accept; the server decides by content, not by name (Requirement 2). */
export const CV_ACCEPT = '.pdf,.docx,application/pdf,application/vnd.openxmlformats-officedocument.wordprocessingml.document';

/** The server's refusal codes, each with its own message (Requirement 2). */
export const CV_REFUSALS = [
  'cvs.empty',
  'cvs.too-large',
  'cvs.unsupported-format',
  'cvs.macros',
  'cvs.too-many-pages',
  'cvs.protected',
  'cvs.damaged',
  'cvs.archive-limits',
  'cvs.doctype',
  'cvs.too-slow',
  'cvs.text-too-long',
  'cvs.already-exists',
  'cvs.retention-ended',
  'cvs.changed',
  'cvs.no-text',
  'cvs.unreadable',
  'cvs.pdf-limits',
] as const;

export type CvRefusal = (typeof CV_REFUSALS)[number];

export const isCvRefusal = (code: string | undefined): code is CvRefusal => CV_REFUSALS.includes(code as CvRefusal);

export const cvUrl = (candidateId: string) => `${candidateUrl(candidateId)}/cv`;

const form = (file: File) => {
  const body = new FormData();
  body.append('file', file);
  return body;
};

export const cvApi = {
  get: (api: ApiClient, candidateId: string) => api.request<CandidateCv>(cvUrl(candidateId)),
  upload: (api: ApiClient, candidateId: string, file: File) => api.request<CandidateCv>(cvUrl(candidateId), { method: 'POST', body: form(file) }),
  replace: (api: ApiClient, candidateId: string, cvId: string, file: File) =>
    api.request<CandidateCv>(`${cvUrl(candidateId)}/${encodeURIComponent(cvId)}/replace`, { method: 'POST', body: form(file) }),
  remove: (api: ApiClient, candidateId: string, cvId: string) => api.request<CandidateCv>(`${cvUrl(candidateId)}/${encodeURIComponent(cvId)}`, { method: 'DELETE' }),
  evidenceText: (api: ApiClient, candidateId: string, cvId: string) => api.request<CvEvidenceText>(`${cvUrl(candidateId)}/${encodeURIComponent(cvId)}/evidence-text`),
  original: (api: ApiClient, candidateId: string, cvId: string) => api.requestFile(`${cvUrl(candidateId)}/${encodeURIComponent(cvId)}/original`),
};

/** Saves a file answer as the browser's download, under the name the server gave it. */
export function saveFile(blob: Blob, fileName: string) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.rel = 'noopener';
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 0);
}

/** A size in the person's language: "245 KB", "4.8 MB" (1 KB = 1,024 bytes, as the 5 MB limit). */
export function formatSize(bytes: number, language: string): string {
  const unit = bytes >= 1024 * 1024 ? 'megabyte' : 'kilobyte';
  const value = unit === 'megabyte' ? bytes / (1024 * 1024) : Math.max(1, Math.round(bytes / 1024));
  return new Intl.NumberFormat(language, { style: 'unit', unit, unitDisplay: 'short', maximumFractionDigits: 1 }).format(value);
}
