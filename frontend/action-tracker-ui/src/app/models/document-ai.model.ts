/**
 * AI document parsing settings (WO-2026-14 MM-1 API, MM-4 screen) — `/api/document-ai-config`, as the API writes them.
 *
 * The API key is write-only: no response carries it in any form, only `hasApiKey`. The page never puts a key into a
 * form value it received, never logs it and never puts it in an address — it leaves only in the body of the PUT.
 */

/** `GET /api/document-ai-config` (`DocumentAiConfigDto`). */
export interface DocumentAiConfig {
  /** "" = not set. */
  baseUrl: string;
  /** The saved switch. */
  isEnabled: boolean;
  /** What users get (`GET /api/document-ai/status`): switched on and `problems` empty. */
  isActive: boolean;
  maxWaitMinutes: number;
  importsPerUserPerHour: number;
  hasApiKey: boolean;
  /** False while `problems` holds anything: a save that turns the feature on is refused (422). */
  canEnable: boolean;
  /** Why the feature cannot be on, in words (e.g. the server has no secret-protection key). */
  problems: string[];
  updatedAt?: string;
  /** The id of the user who saved last (not shown: an id, not a name). */
  updatedBy?: string;
}

/** `PUT /api/document-ai-config` — every field missing keeps its value; a missing or blank `apiKey` keeps the saved key. */
export interface UpdateDocumentAiConfig {
  baseUrl?: string;
  apiKey?: string;
  isEnabled?: boolean;
  maxWaitMinutes?: number;
  importsPerUserPerHour?: number;
}

/** The step of the connection test that failed. */
export type DocumentAiTestStep = 'address' | 'serverTime' | 'apiKey' | 'capabilities';

export interface DocumentAiTestFailure {
  step: DocumentAiTestStep | string;
  /** The failure kind's name (e.g. `Unauthorized`); missing for `address` / `apiKey`. */
  kind?: string;
  statusCode?: number;
  /** The application's sentence. */
  message: string;
  /** The document service's own message, plain text, the key removed (administrators only). */
  serviceMessage?: string;
}

/** `POST /api/document-ai-config/test` (`DocumentAiTestResultDto`): GetServerTime (no key), then GetCapabilities. */
export interface DocumentAiTestResult {
  ok: boolean;
  testedAt: string;
  baseUrl: string;
  /** GetServerTime answered; missing = not tried (no address). */
  reachable?: boolean;
  serverTime?: string;
  /** GetCapabilities accepted the key; missing = not tried. */
  keyAccepted?: boolean;
  documentExtensions: string[];
  maxPdfSizeMB?: number;
  maxPagesLimit?: number;
  /** Both `.pdf` and `.docx` are read (WO-2026-14 Q5). */
  readsPdfAndDocx?: boolean;
  /** Always set: the job calls cannot be checked without sending a file. */
  jobsNote: string;
  failure?: DocumentAiTestFailure;
}

/** `GET /api/document-ai/status` — any signed-in user: whether importing minutes is offered. */
export interface DocumentAiStatus {
  enabled: boolean;
}
