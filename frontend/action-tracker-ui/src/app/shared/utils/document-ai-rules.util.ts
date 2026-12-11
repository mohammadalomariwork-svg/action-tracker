import { DocumentAiConfig, UpdateDocumentAiConfig } from '../../models/document-ai.model';

/**
 * WO-2026-14 MM-4: the AI document parsing settings form — what a save sends and the checks made
 * before it is sent.
 *
 * Client copy of `DocumentAiRules` (`BaseUrlProblem`, `ApiKeyProblem`, `MaxWaitMinutesProblem`,
 * `ImportsPerHourProblem`, `NormalizeBaseUrl`, the limits and their sentences) — **change both
 * together**. The server's checks stay the final word (it answers 400 with the same sentences).
 *
 * The API key is write-only: a save sends it only when one was typed, and no sentence here ever
 * repeats it.
 */

export const DOCUMENT_AI_BASE_URL_MAX = 500;
export const DOCUMENT_AI_API_KEY_MAX = 500;
export const DOCUMENT_AI_MAX_WAIT_MIN = 5;
export const DOCUMENT_AI_MAX_WAIT_MAX = 120;
export const DOCUMENT_AI_IMPORTS_MIN = 1;
export const DOCUMENT_AI_IMPORTS_MAX = 100;

/** The form's values as typed (numbers as text, the key as typed). */
export interface DocumentAiFormValues {
  baseUrl: string;
  apiKey: string;
  isEnabled: boolean;
  maxWaitMinutes: string;
  importsPerUserPerHour: string;
}

export type DocumentAiField = 'baseUrl' | 'apiKey' | 'maxWaitMinutes' | 'importsPerUserPerHour';

/** The form as the saved settings fill it — never with a key. */
export function documentAiFormOf(config: DocumentAiConfig): DocumentAiFormValues {
  return {
    baseUrl: config.baseUrl ?? '',
    apiKey: '',
    isEnabled: config.isEnabled,
    maxWaitMinutes: String(config.maxWaitMinutes),
    importsPerUserPerHour: String(config.importsPerUserPerHour),
  };
}

/** Trimmed, without trailing slashes (`DocumentAiRules.NormalizeBaseUrl`). */
export function normalizeDocumentAiBaseUrl(url: string | null | undefined): string {
  return (url ?? '').trim().replace(/\/+$/, '');
}

/** Null when the address may be saved; "" is allowed (not set). */
export function documentAiBaseUrlProblem(url: string | null | undefined): string | null {
  const value = normalizeDocumentAiBaseUrl(url);
  if (value.length === 0) return null;
  if (value.length > DOCUMENT_AI_BASE_URL_MAX) return `The address may be at most ${DOCUMENT_AI_BASE_URL_MAX} characters.`;
  let uri: URL;
  try {
    uri = new URL(value);
  } catch {
    return 'The address must be an absolute address, such as https://server/OConverter.';
  }
  if (!uri.hostname) return 'The address must be an absolute address, such as https://server/OConverter.';
  if (uri.protocol !== 'https:') return 'The address must start with https://.';
  if (uri.username || uri.password) return 'The address must not hold a user name or password.';
  if (uri.search || uri.hash || value.includes('?') || value.includes('#')) {
    return 'The address must not hold a query (?…) or a fragment (#…).';
  }
  return null;
}

/** The key as it is sent: trimmed (a key has no spaces, so a pasted line break or space is dropped). */
export function documentAiKeyToSend(key: string | null | undefined): string {
  return (key ?? '').trim();
}

/** Null when a new key has an acceptable form — 1–500 visible ASCII characters, no spaces. Never repeats the key. */
export function documentAiApiKeyProblem(key: string): string | null {
  if (key.length > DOCUMENT_AI_API_KEY_MAX) return `The API key may be at most ${DOCUMENT_AI_API_KEY_MAX} characters.`;
  for (const c of key) {
    const code = c.codePointAt(0)!;
    if (code <= 0x20 || code >= 0x7f) return 'The API key may hold only visible ASCII characters, without spaces.';
  }
  return null;
}

/** A whole number typed in a field, or null. */
export function wholeNumber(value: string): number | null {
  const v = value.trim();
  return /^-?\d+$/.test(v) ? Number(v) : null;
}

export function documentAiMaxWaitProblem(value: string): string | null {
  const n = wholeNumber(value);
  return n === null || n < DOCUMENT_AI_MAX_WAIT_MIN || n > DOCUMENT_AI_MAX_WAIT_MAX
    ? `The longest wait must be from ${DOCUMENT_AI_MAX_WAIT_MIN} to ${DOCUMENT_AI_MAX_WAIT_MAX} minutes.`
    : null;
}

export function documentAiImportsProblem(value: string): string | null {
  const n = wholeNumber(value);
  return n === null || n < DOCUMENT_AI_IMPORTS_MIN || n > DOCUMENT_AI_IMPORTS_MAX
    ? `Imports per user per hour must be from ${DOCUMENT_AI_IMPORTS_MIN} to ${DOCUMENT_AI_IMPORTS_MAX}.`
    : null;
}

/**
 * The PUT body: only what differs from the saved settings (the API keeps every field left out);
 * the key only when one was typed.
 */
export function documentAiChanges(saved: DocumentAiConfig, form: DocumentAiFormValues): UpdateDocumentAiConfig {
  const body: UpdateDocumentAiConfig = {};
  const baseUrl = normalizeDocumentAiBaseUrl(form.baseUrl);
  if (baseUrl !== normalizeDocumentAiBaseUrl(saved.baseUrl)) body.baseUrl = baseUrl;
  const key = documentAiKeyToSend(form.apiKey);
  if (key) body.apiKey = key;
  if (form.isEnabled !== saved.isEnabled) body.isEnabled = form.isEnabled;
  const wait = wholeNumber(form.maxWaitMinutes);
  if (wait === null ? form.maxWaitMinutes.trim() !== String(saved.maxWaitMinutes) : wait !== saved.maxWaitMinutes) {
    body.maxWaitMinutes = wait ?? NaN;
  }
  const imports = wholeNumber(form.importsPerUserPerHour);
  if (imports === null ? form.importsPerUserPerHour.trim() !== String(saved.importsPerUserPerHour) : imports !== saved.importsPerUserPerHour) {
    body.importsPerUserPerHour = imports ?? NaN;
  }
  return body;
}

/** The checks of the fields a save would send, in the form's order (the server checks only those). */
export function documentAiProblems(saved: DocumentAiConfig, form: DocumentAiFormValues): Partial<Record<DocumentAiField, string>> {
  const changes = documentAiChanges(saved, form);
  const problems: Partial<Record<DocumentAiField, string>> = {};
  if ('baseUrl' in changes) {
    const p = documentAiBaseUrlProblem(changes.baseUrl);
    if (p) problems.baseUrl = p;
  }
  if (changes.apiKey) {
    const p = documentAiApiKeyProblem(changes.apiKey);
    if (p) problems.apiKey = p;
  }
  if ('maxWaitMinutes' in changes) {
    const p = documentAiMaxWaitProblem(form.maxWaitMinutes);
    if (p) problems.maxWaitMinutes = p;
  }
  if ('importsPerUserPerHour' in changes) {
    const p = documentAiImportsProblem(form.importsPerUserPerHour);
    if (p) problems.importsPerUserPerHour = p;
  }
  return problems;
}

/**
 * The 400's field errors (`errors`, keyed by the DTO's property names in PascalCase) on the form's
 * fields; anything else under `other`.
 */
export function documentAiFieldErrors(errors: unknown): { fields: Partial<Record<DocumentAiField, string>>; other: string[] } {
  const fields: Partial<Record<DocumentAiField, string>> = {};
  const other: string[] = [];
  if (!errors || typeof errors !== 'object') return { fields, other };
  const names: Record<string, DocumentAiField> = {
    baseurl: 'baseUrl', apikey: 'apiKey', maxwaitminutes: 'maxWaitMinutes', importsperuserperhour: 'importsPerUserPerHour',
  };
  for (const [key, value] of Object.entries(errors as Record<string, unknown>)) {
    const texts = (Array.isArray(value) ? value : [value]).filter((v): v is string => typeof v === 'string' && !!v);
    if (texts.length === 0) continue;
    const field = names[key.replace(/^\$\./, '').toLowerCase()];
    if (field && !fields[field]) fields[field] = texts.join(' ');
    else other.push(...texts);
  }
  return { fields, other };
}
