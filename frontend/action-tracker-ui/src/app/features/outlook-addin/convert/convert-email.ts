import { HttpErrorResponse } from '@angular/common/http';
import { AbstractControl, ValidationErrors } from '@angular/forms';
import {
  EmailLinkRecord,
  EmailMessagePayload,
  OutlookAddinDocumentLimits,
  WorkspaceTarget,
  WorkspaceTargetFor,
} from '../models/outlook-addin.models';
import { ATTACHMENT_NOT_A_FILE_MESSAGE, MailAttachment, OutlookEmail } from '../models/outlook-mail.models';

/**
 * WO-2026-13 O-5: what the convert forms take from the e-mail and how they judge its files. Pure functions — no
 * Angular service, no Office.js. The upload rules are the server's (`GET /context` reads them from DocumentService); nothing
 * here keeps its own copy of them.
 */

/** The record types a conversion makes, as `GET /links` names them. */
export type ConvertedType = EmailLinkRecord['entityType'];

/**
 * The description's limit: the column the server cuts at (`EmailConversionService` reads it from the EF model; the
 * web action form's `DESC_MAX`). Shown beside the counter only — the pane never refuses a longer text: the server cuts
 * it and says so, and the e-mail's whole text is kept with the record (AM-3).
 */
export const DESCRIPTION_LIMIT = 5000;

/** The longest title / name the create DTOs accept (`[MaxLength(255)]`; the web project form's `maxLength(255)`). */
export const TITLE_MAX_LENGTH = 255;

/** At most this many addresses go to `targets/assignees` (the server's own cap). */
export const SUGGESTION_ADDRESS_MAX = 50;

/** AM-3, decision 2: the sentence shown with the e-mail's files on the project form. */
export const PROJECT_FILES_SENTENCE =
  'Files are not kept on a project. Add them to an action item, a status update or a decision.';

/**
 * `required` that a text of spaces does not pass: the form sends the title / name trimmed, and the create DTOs'
 * `[Required]` refuses an empty or blank one.
 */
export function requiredText(control: AbstractControl): ValidationErrors | null {
  return typeof control.value === 'string' && control.value.trim() ? null : { required: true };
}

/** The form's first field: the subject without "RE:" / "FW:" (Outlook's normalized subject), else the subject. */
export function cleanSubject(email: OutlookEmail): string {
  return email.normalizedSubject.trim() || email.subject.trim();
}

/** The `email` block of a conversion: the message id, the subject, sender and date as read, and the text (AM-3). */
export function emailPayload(email: OutlookEmail): EmailMessagePayload {
  const payload: EmailMessagePayload = { internetMessageId: email.internetMessageId };
  if (email.conversationId) payload.conversationId = email.conversationId;
  if (email.subject) payload.subject = email.subject;
  if (email.sender?.name) payload.senderName = email.sender.name;
  if (email.sender?.email) payload.senderEmail = email.sender.email;
  if (email.receivedAt) payload.receivedAt = email.receivedAt;
  if (email.bodyText) payload.bodyText = email.bodyText;
  return payload;
}

/** The sender's and recipients' addresses, each once (any case), sender first; at most {@link SUGGESTION_ADDRESS_MAX}. */
export function suggestionAddresses(email: OutlookEmail): string[] {
  const seen = new Set<string>();
  const out: string[] = [];
  for (const who of [email.sender, ...email.to, ...email.cc]) {
    const address = who?.email?.trim();
    if (!address || seen.has(address.toLowerCase())) continue;
    seen.add(address.toLowerCase());
    out.push(address);
    if (out.length === SUGGESTION_ADDRESS_MAX) break;
  }
  return out;
}

/** One of the e-mail's files on a form: whether it may be ticked, and if not, why. */
export interface FileChoice {
  attachment: MailAttachment;
  /** Why it cannot be attached; null when it can. */
  reason: string | null;
}

/**
 * The e-mail's files as the action-item form lists them: a file of an accepted type within the size limit can be
 * ticked; anything else is listed disabled with the reason (AM-3, decision 3). Extensions and size are the server's.
 */
export function fileChoices(attachments: readonly MailAttachment[], limits: OutlookAddinDocumentLimits): FileChoice[] {
  const accepted = new Set(limits.allowedExtensions.map(e => e.toLowerCase()));
  return attachments.map(attachment => ({ attachment, reason: fileRefusal(attachment, limits, accepted) }));
}

function fileRefusal(a: MailAttachment, limits: OutlookAddinDocumentLimits, accepted: Set<string>): string | null {
  if (a.kind !== 'file') return ATTACHMENT_NOT_A_FILE_MESSAGE;
  if (!a.extension || !accepted.has(a.extension)) {
    return `This file type is not accepted. Accepted: ${limits.allowedExtensions.join(', ')}.`;
  }
  if (a.size > limits.maxFileSizeBytes) return `Larger than ${formatSize(limits.maxFileSizeBytes)}, the most a file may be.`;
  return null;
}

/** "2.3 MB", "47 KB", "900 bytes". */
export function formatSize(bytes: number): string {
  if (bytes >= 1024 * 1024) {
    const mb = bytes / (1024 * 1024);
    return `${mb >= 10 || Number.isInteger(mb) ? Math.round(mb) : mb.toFixed(1)} MB`;
  }
  if (bytes >= 1024) return `${Math.round(bytes / 1024)} KB`;
  return bytes === 1 ? '1 byte' : `${bytes} bytes`;
}

/** The newest record of that type already made from the e-mail (links are newest first), or null. */
export function duplicateOf(records: readonly EmailLinkRecord[], type: ConvertedType): EmailLinkRecord | null {
  return records.find(r => r.entityType === type) ?? null;
}

/** Q8: the duplicate notice. */
export function duplicateMessage(record: EmailLinkRecord): string {
  const what = record.entityType === 'Project' ? 'A project' : 'An action item';
  return `${what} was already created from this e-mail (${record.code}). Create another?`;
}

/** A record of that type that is in `after` but was not in `before` — the one a lost answer created — or null. */
export function newRecord(
  before: readonly EmailLinkRecord[],
  after: readonly EmailLinkRecord[],
  type: ConvertedType,
): EmailLinkRecord | null {
  const known = new Set(before.filter(r => r.entityType === type).map(r => r.entityId.toLowerCase()));
  return after.find(r => r.entityType === type && !known.has(r.entityId.toLowerCase())) ?? null;
}

/**
 * The answer did not arrive, or the server failed: the record may or may not exist (as the dashboard builder treats a
 * lost save). 503 carries a reason of its own (tags unavailable) and created nothing.
 */
export function answerLost(err: unknown): boolean {
  const status = (err as Partial<HttpErrorResponse> | null)?.status ?? 0;
  return status === 0 || (status >= 500 && status !== 503);
}

// ── The last workspace used, per user and kind (`localStorage`; an id only) ─────────────────────────────────────────

const WORKSPACE_KEY = 'ku-addin-workspace';

function workspaceKey(userId: string, kind: WorkspaceTargetFor): string {
  return `${WORKSPACE_KEY}:${kind}:${userId.toLowerCase()}`;
}

export function rememberWorkspace(storage: Storage | null, userId: string, kind: WorkspaceTargetFor, workspaceId: string): void {
  try {
    storage?.setItem(workspaceKey(userId, kind), workspaceId);
  } catch {
    // No storage: the pane simply does not remember.
  }
}

export function rememberedWorkspace(storage: Storage | null, userId: string, kind: WorkspaceTargetFor): string | null {
  try {
    return storage?.getItem(workspaceKey(userId, kind)) ?? null;
  } catch {
    return null;
  }
}

/** The workspace to preselect: the one used last when it is still a target, else the only target, else none. */
export function preferredWorkspace(targets: readonly WorkspaceTarget[], remembered: string | null): string | null {
  const last = remembered?.toLowerCase();
  const match = last ? targets.find(t => t.workspaceId.toLowerCase() === last) : undefined;
  if (match) return match.workspaceId;
  return targets.length === 1 ? targets[0].workspaceId : null;
}

/** `yyyy-MM-dd` of an API date. */
export function dayOf(value: string | null | undefined): string {
  return value ? value.slice(0, 10) : '';
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "9 Dec 2026" for `2026-12-09` (the date as written, no time zone involved). */
export function shortDay(value: string | null | undefined): string {
  const day = dayOf(value);
  const [y, m, d] = day.split('-').map(Number);
  return y && m && d ? `${d} ${MONTHS[m - 1]} ${y}` : '';
}
