import { Injectable, NgZone, inject } from '@angular/core';
import {
  ATTACHMENT_EMAIL_CHANGED_MESSAGE,
  ATTACHMENT_NOT_A_FILE_MESSAGE,
  ATTACHMENT_NOT_FOUND_MESSAGE,
  ATTACHMENT_UNREADABLE_MESSAGE,
  MailAddress,
  MailAttachment,
  MailAttachmentError,
  MailReadState,
  OutlookEmail,
  UnsupportedReason,
} from '../models/outlook-mail.models';
import { OfficeAsyncResult, OfficeAttachmentContent, OfficeAttachmentDetails, OfficeMailItem } from './office-js.types';
import { OfficeHostService } from './office-host.service';

/**
 * WO-2026-13 O-4: the selected e-mail, read from Outlook. **The only code that touches the mailbox part of Office.js**
 * ({@link OfficeOutlookMailService}); {@link FakeOutlookMailService} stands behind the same interface for specs and for
 * a development build in a plain browser tab (`?mock=1`).
 *
 * Reading is local: nothing read here is sent anywhere by this service.
 */
export abstract class OutlookMailService {
  /** True for the development sample e-mails. */
  abstract readonly isSample: boolean;

  /** Reads the selected item. Never rejects: a failure is `{ kind: 'failed' }`. */
  abstract read(): Promise<MailReadState>;

  /**
   * Calls `onChange` each time another item is selected while the pane is pinned (`ItemChanged`). Registers once;
   * resolves with whether Outlook accepted the handler.
   */
  abstract watch(onChange: () => void): Promise<boolean>;

  /**
   * The content of one of `email`'s files as a `File`, read only when asked (O-5 asks for the ticked files at Create).
   * Rejects with a {@link MailAttachmentError} carrying the sentence to show: the e-mail is no longer the selected one,
   * the attachment is not a file, or Outlook did not give it.
   */
  abstract readAttachment(email: OutlookEmail, attachmentId: string): Promise<File>;
}

/** How long the pane waits for Outlook to give the body before it treats it as unreadable. */
export const BODY_READ_TIMEOUT_MS = 15_000;

/** `Office.EventType.ItemChanged` / `Office.CoercionType.Text`, for clients whose Office.js lacks the enums. */
const ITEM_CHANGED_EVENT = 'olkItemSelectedChanged';
const COERCION_TEXT = 'text';

/** Content types of the file kinds KUmmand Center accepts; anything else is sent as `application/octet-stream`. */
const CONTENT_TYPES: Record<string, string> = {
  '.pdf': 'application/pdf',
  '.doc': 'application/msword',
  '.docx': 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
  '.xls': 'application/vnd.ms-excel',
  '.xlsx': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  '.ppt': 'application/vnd.ms-powerpoint',
  '.pptx': 'application/vnd.openxmlformats-officedocument.presentationml.presentation',
};

/** The office.js implementation: reads `Office.context.mailbox.item` through {@link OfficeHostService}. */
@Injectable()
export class OfficeOutlookMailService extends OutlookMailService {
  private readonly host = inject(OfficeHostService);
  private readonly zone = inject(NgZone);
  readonly isSample = false;
  private watching: Promise<boolean> | null = null;

  async read(): Promise<MailReadState> {
    const state = await this.host.ready();
    if (state !== 'outlook') return { kind: state === 'unavailable' ? 'failed' : 'no-host' };
    let item: OfficeMailItem | null;
    let email: OutlookEmail;
    try {
      item = this.host.office()?.context?.mailbox?.item ?? null;
      if (!item) return { kind: 'none' };
      const unsupported = unsupportedReason(item);
      if (unsupported) return { kind: 'unsupported', reason: unsupported };
      email = readBasics(item);
    } catch {
      return { kind: 'failed' };
    }
    email.attachments = readAttachmentList(item);
    email.bodyText = await this.readBody(item);
    return { kind: 'ready', email };
  }

  watch(onChange: () => void): Promise<boolean> {
    return (this.watching ??= this.register(onChange));
  }

  async readAttachment(email: OutlookEmail, attachmentId: string): Promise<File> {
    const attachment = email.attachments?.find(a => a.id === attachmentId);
    if (!attachment) throw new MailAttachmentError(ATTACHMENT_NOT_FOUND_MESSAGE);
    if (attachment.kind !== 'file') throw new MailAttachmentError(ATTACHMENT_NOT_A_FILE_MESSAGE);
    let item: OfficeMailItem | null = null;
    try {
      item = this.host.office()?.context?.mailbox?.item ?? null;
    } catch { /* below */ }
    // Outlook reads attachments of the selected item only: a pinned pane may have moved on since the e-mail was read.
    if (!item || stringOf(item.internetMessageId) !== email.internetMessageId) {
      throw new MailAttachmentError(ATTACHMENT_EMAIL_CHANGED_MESSAGE);
    }
    const content = await new Promise<OfficeAttachmentContent | null>(resolve => {
      try {
        if (typeof item!.getAttachmentContentAsync !== 'function') { resolve(null); return; }
        item!.getAttachmentContentAsync(attachmentId, (result: OfficeAsyncResult<OfficeAttachmentContent>) =>
          resolve(result?.status === 'succeeded' && result.value ? result.value : null));
      } catch {
        resolve(null);
      }
    });
    if (!content) throw new MailAttachmentError(ATTACHMENT_UNREADABLE_MESSAGE);
    if (content.format !== 'base64') throw new MailAttachmentError(ATTACHMENT_NOT_A_FILE_MESSAGE);
    let bytes: Uint8Array<ArrayBuffer>;
    try {
      bytes = base64ToBytes(content.content);
    } catch {
      throw new MailAttachmentError(ATTACHMENT_UNREADABLE_MESSAGE);
    }
    return new File([bytes], attachment.name, { type: contentTypeFor(attachment.extension) });
  }

  private readBody(item: OfficeMailItem): Promise<string | null> {
    const coercion = this.host.office()?.CoercionType?.Text ?? COERCION_TEXT;
    return new Promise<string | null>(resolve => {
      const timer = setTimeout(() => resolve(null), BODY_READ_TIMEOUT_MS);
      const done = (text: string | null) => { clearTimeout(timer); resolve(text); };
      try {
        if (!item.body || typeof item.body.getAsync !== 'function') { done(null); return; }
        item.body.getAsync(coercion, result =>
          done(result?.status === 'succeeded' ? (typeof result.value === 'string' ? result.value : '') : null));
      } catch {
        done(null);
      }
    });
  }

  private register(onChange: () => void): Promise<boolean> {
    const office = this.host.office();
    const mailbox = this.host.state() === 'outlook' ? office?.context?.mailbox : undefined;
    if (!office || !mailbox || typeof mailbox.addHandlerAsync !== 'function') return Promise.resolve(false);
    const eventType = office.EventType.ItemChanged ?? ITEM_CHANGED_EVENT;
    return new Promise<boolean>(resolve => {
      try {
        // Microsoft: when the event fires, `Office.context.mailbox.item` already is the new selection (or null).
        mailbox.addHandlerAsync!(eventType, () => this.zone.run(onChange), result => resolve(result?.status === 'succeeded'));
      } catch {
        resolve(false);
      }
    });
  }
}

/** Why `item` cannot be used, or null for a received or sent e-mail. Exported for the specs. */
export function unsupportedReason(item: OfficeMailItem): UnsupportedReason | null {
  if (item.itemType !== 'message') return 'not-message';
  // Read mode gives the subject as a string; compose mode gives an object with getAsync.
  if (typeof item.subject !== 'string') return 'compose';
  if (/^IPM\.Schedule\.Meeting\./i.test(item.itemClass ?? '')) return 'meeting';
  if (!stringOf(item.internetMessageId)) return 'no-message-id';
  return null;
}

function readBasics(item: OfficeMailItem): OutlookEmail {
  const subject = typeof item.subject === 'string' ? item.subject : '';
  const normalized = typeof item.normalizedSubject === 'string' && item.normalizedSubject.trim() ? item.normalizedSubject : subject;
  return {
    internetMessageId: stringOf(item.internetMessageId),
    conversationId: stringOf(item.conversationId) || null,
    subject,
    normalizedSubject: normalized,
    sender: addressOf(item.from),
    to: addressesOf(item.to),
    cc: addressesOf(item.cc),
    receivedAt: isoOf(item.dateTimeCreated),
    bodyText: null,
    attachments: null,
  };
}

/** The attachment list without inline images; null when Outlook does not give it. */
function readAttachmentList(item: OfficeMailItem): MailAttachment[] | null {
  try {
    const list = item.attachments;
    if (!Array.isArray(list)) return null;
    return list.filter(a => a && !a.isInline).map(toAttachment);
  } catch {
    return null;
  }
}

function toAttachment(a: OfficeAttachmentDetails): MailAttachment {
  const name = typeof a.name === 'string' ? a.name : '';
  const type = String(a.attachmentType ?? '').toLowerCase();
  return {
    id: String(a.id),
    name,
    size: Number.isFinite(a.size) && a.size > 0 ? a.size : 0,
    extension: extensionOf(name),
    kind: type === 'file' || type === 'item' || type === 'cloud' ? type : 'other',
  };
}

/** ".pdf" for "Plan.v2.PDF"; "" without one. */
export function extensionOf(name: string): string {
  const dot = name.lastIndexOf('.');
  return dot > 0 && dot < name.length - 1 ? name.slice(dot).toLowerCase() : '';
}

export function contentTypeFor(extension: string): string {
  return CONTENT_TYPES[extension] ?? 'application/octet-stream';
}

export function base64ToBytes(base64: string): Uint8Array<ArrayBuffer> {
  const binary = atob(base64.replace(/\s+/g, ''));
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return bytes;
}

function stringOf(value: unknown): string {
  if (typeof value === 'string') return value.trim();
  if (typeof value === 'number') return String(value);
  return '';
}

function addressOf(value: unknown): MailAddress | null {
  if (!value || typeof value !== 'object') return null;
  const v = value as { displayName?: unknown; emailAddress?: unknown };
  const email = typeof v.emailAddress === 'string' ? v.emailAddress.trim() : '';
  const name = typeof v.displayName === 'string' ? v.displayName.trim() : '';
  return email || name ? { name, email } : null;
}

function addressesOf(value: unknown): MailAddress[] {
  return Array.isArray(value) ? value.map(addressOf).filter((a): a is MailAddress => a !== null) : [];
}

function isoOf(value: unknown): string | null {
  const date = value instanceof Date ? value : typeof value === 'string' ? new Date(value) : null;
  return date && !Number.isNaN(date.getTime()) ? date.toISOString() : null;
}
