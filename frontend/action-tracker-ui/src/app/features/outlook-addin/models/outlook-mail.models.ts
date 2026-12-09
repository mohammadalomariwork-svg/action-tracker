/**
 * WO-2026-13 O-4: the e-mail the pane works with, as `OutlookMailService` reads it from Outlook. Text only: nothing here
 * is ever rendered as HTML, sent to the server before the user presses Create (O-5), or written to a log.
 */

/** A sender or recipient, as Outlook gives it. */
export interface MailAddress {
  name: string;
  email: string;
}

/**
 * One attachment the user may tick (inline images are left out). `kind` is Outlook's attachment type: only a `file` has
 * content that becomes a `File`; an attached e-mail or calendar item (`item`) and a cloud link (`cloud`) do not.
 */
export interface MailAttachment {
  id: string;
  name: string;
  /** Bytes, as Outlook reports them. */
  size: number;
  /** Lower case with the dot (".pdf"), or "" when the name has none. Microsoft: use the extension, not `contentType`. */
  extension: string;
  kind: 'file' | 'item' | 'cloud' | 'other';
}

/** The selected e-mail, read once when the pane shows it. */
export interface OutlookEmail {
  /** The `Message-ID` header: the e-mail's identity for `GET /links` and the e-mail link. Never empty here. */
  internetMessageId: string;
  conversationId: string | null;
  /** As received. */
  subject: string;
  /** Without leading "RE:" / "FW:" prefixes, as Outlook gives it (`normalizedSubject`); falls back to the subject. */
  normalizedSubject: string;
  /** Outlook's `from`: the mailbox owner when a delegate sent on their behalf. */
  sender: MailAddress | null;
  to: MailAddress[];
  cc: MailAddress[];
  /** ISO 8601. Outlook's `dateTimeCreated` — Office.js has no received-time property (Microsoft Learn, 2026-12). */
  receivedAt: string | null;
  /** The body as plain text; null when Outlook did not give it (a protected e-mail, or a failure). */
  bodyText: string | null;
  /** Inline images left out; null when Outlook did not give the list. */
  attachments: MailAttachment[] | null;
}

/** Why the selected item cannot be used. */
export type UnsupportedReason =
  /** A meeting request, response or cancellation (`IPM.Schedule.Meeting.*`). */
  | 'meeting'
  /** An appointment or anything else that is not a message. */
  | 'not-message'
  /** An e-mail being written (compose form). */
  | 'compose'
  /** A message without a `Message-ID` yet (a draft, or one just sent). */
  | 'no-message-id';

/** What reading the selected item ended with. */
export type MailReadState =
  | { kind: 'loading' }
  /** Not inside Outlook (a development build in a plain tab without sample e-mails). */
  | { kind: 'no-host' }
  /** Nothing selected (or several items). */
  | { kind: 'none' }
  | { kind: 'unsupported'; reason: UnsupportedReason }
  /** Outlook did not answer; "Try again" may help. */
  | { kind: 'failed' }
  | { kind: 'ready'; email: OutlookEmail };

/** Whether Outlook gave both the body and the attachment list (false for a protected e-mail, for instance). */
export function contentReadable(email: OutlookEmail): boolean {
  return email.bodyText !== null && email.attachments !== null;
}

/** A refusal of `OutlookMailService.readAttachment`, with the sentence to show. */
export class MailAttachmentError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'MailAttachmentError';
  }
}

export const ATTACHMENT_EMAIL_CHANGED_MESSAGE =
  'This e-mail is no longer the one selected in Outlook. Select it again to attach its files.';
export const ATTACHMENT_NOT_A_FILE_MESSAGE =
  'Only files can be attached. Attached e-mails, calendar items and cloud links cannot.';
export const ATTACHMENT_UNREADABLE_MESSAGE = 'Outlook could not give the pane this file.';
export const ATTACHMENT_NOT_FOUND_MESSAGE = 'This file is not part of the e-mail.';
