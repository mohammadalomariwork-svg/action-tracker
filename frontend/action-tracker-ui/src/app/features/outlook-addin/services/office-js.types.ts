/**
 * WO-2026-13 O-3: the few parts of Office.js the pane uses, typed here so no `@types/office-js` package is needed.
 * Office.js itself is loaded from Microsoft's CDN by {@link OfficeHostService}, only on the pane's routes.
 */
export interface OfficeAsyncResult<T> {
  /** `Office.AsyncResultStatus`: "succeeded" | "failed". */
  status: string;
  value: T;
  error?: { code: number; message: string; name?: string };
}

export interface OfficeDialogMessageArgs {
  message: string;
  /** The sender's origin (DialogApi 1.2); missing on older clients. */
  origin?: string;
}

export interface OfficeDialogEventArgs {
  /** 12002 page not found, 12003 HTTP page, 12006 closed by the user. */
  error: number;
}

export interface OfficeDialog {
  close(): void;
  addEventHandler(eventType: string, handler: (args: OfficeDialogMessageArgs & OfficeDialogEventArgs) => void): void;
}

export interface OfficeDialogOptions {
  height?: number;
  width?: number;
  displayInIframe?: boolean;
  promptBeforeOpen?: boolean;
}

export interface OfficeReadyInfo {
  host: string | null;
  platform: string | null;
}

/** WO-2026-13 O-4: `Office.EmailAddressDetails`. */
export interface OfficeEmailAddressDetails {
  displayName?: string;
  emailAddress?: string;
}

/** WO-2026-13 O-4: `Office.AttachmentDetails` (`contentType` is deprecated: the extension is used instead). */
export interface OfficeAttachmentDetails {
  id: string;
  name: string;
  size: number;
  isInline: boolean;
  /** "file" | "item" | "cloud" (`MailboxEnums.AttachmentType`). */
  attachmentType: string;
}

/** WO-2026-13 O-4: `Office.AttachmentContent` (Mailbox 1.8). `format` "base64" for a file; "url" / "eml" / "iCalendar" otherwise. */
export interface OfficeAttachmentContent {
  format: string;
  content: string;
}

/**
 * WO-2026-13 O-4: the selected item as the pane reads it — `Office.MessageRead`. In compose mode `subject` is an object
 * (with `getAsync`), not a string; everything is typed loosely so such an item is recognised rather than mistyped.
 */
export interface OfficeMailItem {
  /** "message" | "appointment" (`MailboxEnums.ItemType`). A message may also be a meeting request or response. */
  itemType?: string;
  /** e.g. "IPM.Note", "IPM.Schedule.Meeting.Request". */
  itemClass?: string;
  subject?: unknown;
  normalizedSubject?: unknown;
  internetMessageId?: unknown;
  conversationId?: unknown;
  from?: OfficeEmailAddressDetails | null;
  to?: unknown;
  cc?: unknown;
  dateTimeCreated?: unknown;
  attachments?: OfficeAttachmentDetails[];
  body?: { getAsync(coercionType: string, callback: (result: OfficeAsyncResult<string>) => void): void };
  getAttachmentContentAsync?(attachmentId: string, callback: (result: OfficeAsyncResult<OfficeAttachmentContent>) => void): void;
}

/** WO-2026-13 O-4: `Office.context.mailbox` — the item, and `ItemChanged` for a pinned pane (Mailbox 1.5 / 1.7). */
export interface OfficeMailbox {
  item: OfficeMailItem | null;
  addHandlerAsync?(eventType: string, handler: (args: { type: string }) => void, callback?: (result: OfficeAsyncResult<unknown>) => void): void;
}

export interface OfficeGlobal {
  onReady(): Promise<OfficeReadyInfo>;
  EventType: { DialogMessageReceived: string; DialogEventReceived: string; ItemChanged?: string };
  AsyncResultStatus: { Succeeded: string; Failed: string };
  CoercionType?: { Text?: string };
  context: {
    requirements: { isSetSupported(name: string, minVersion?: string): boolean };
    ui: {
      displayDialogAsync(url: string, options: OfficeDialogOptions, callback: (result: OfficeAsyncResult<OfficeDialog>) => void): void;
      messageParent(message: string, options?: { targetOrigin: string }): void;
    };
    officeTheme?: { bodyBackgroundColor?: string };
    /** Outlook only. */
    mailbox?: OfficeMailbox;
  };
}
