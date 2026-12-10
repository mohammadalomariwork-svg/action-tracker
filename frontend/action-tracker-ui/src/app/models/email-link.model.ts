/** The record types an e-mail can be turned into through the Outlook add-in (WO-2026-13 O-1, `EmailLinkEntityTypes`). */
export type EmailLinkEntityType = 'ActionItem' | 'Project';

/**
 * WO-2026-13 O-2 / O-6 (AM-3): one e-mail a record was created from, as `GET /api/email-links?entityType=&entityId=`
 * answers it — only to someone who can see the record. Null properties are left out by the API. `bodyText` is the
 * e-mail's plain text: show it as text, never as HTML.
 */
export interface EmailLinkDetail {
  id: string;
  entityType: EmailLinkEntityType;
  entityId: string;
  subject?: string;
  senderName?: string;
  senderEmail?: string;
  /** When the e-mail arrived (Office.js: when the item was created in the mailbox). */
  receivedAt?: string;
  bodyText?: string;
  createdByUserId: string;
  createdByName: string;
  /** When the record was created from it. */
  createdAt: string;
}
