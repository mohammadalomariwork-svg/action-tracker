// WO-2026-13 O-4: a fake `Office.context.mailbox` for the specs of OfficeOutlookMailService. No jasmine here: this file
// is part of the app's TypeScript program (only *.spec.ts files are excluded from it).
import { OfficeAsyncResult, OfficeAttachmentContent, OfficeGlobal, OfficeMailItem, OfficeMailbox } from '../services/office-js.types';
import { fakeOffice } from './fake-office';

/** A received e-mail in read mode, as Outlook on the web gives it. */
export function readMessage(over: Partial<OfficeMailItem> = {}): OfficeMailItem {
  return {
    itemType: 'message',
    itemClass: 'IPM.Note',
    subject: 'RE: Budget <draft>',
    normalizedSubject: 'Budget <draft>',
    internetMessageId: '<id-1@ku-sample.invalid>',
    conversationId: 'conv-1',
    from: { displayName: 'Sara Facilities', emailAddress: 'sara@ku-sample.invalid' },
    to: [{ displayName: 'Mariam Pane', emailAddress: 'mariam@ku-sample.invalid' }],
    cc: [],
    dateTimeCreated: new Date('2026-12-09T06:42:00Z'),
    attachments: [],
    body: { getAsync: (_c, callback) => callback({ status: 'succeeded', value: 'Hello' }) },
    ...over,
  };
}

export interface FakeMailboxOptions {
  item?: OfficeMailItem | null;
  /** Makes `addHandlerAsync` report failure. */
  handlerRefused?: boolean;
  /** Leaves `addHandlerAsync` out (an older client). */
  noHandlers?: boolean;
  /** The answer of `getAttachmentContentAsync` per attachment id. */
  contents?: Record<string, OfficeAsyncResult<OfficeAttachmentContent>>;
}

export function fakeMailbox(opts: FakeMailboxOptions = {}) {
  const calls = { handlers: [] as { type: string; handler: (args: { type: string }) => void }[], contentReads: [] as string[] };
  const mailbox: OfficeMailbox = {
    item: opts.item === undefined ? readMessage() : opts.item,
  };
  if (!opts.noHandlers) {
    mailbox.addHandlerAsync = (type, handler, callback) => {
      calls.handlers.push({ type, handler });
      callback?.({ status: opts.handlerRefused ? 'failed' : 'succeeded', value: undefined });
    };
  }
  const base = fakeOffice();
  const office: OfficeGlobal = {
    ...base.office,
    EventType: { ...base.office.EventType, ItemChanged: 'olkItemSelectedChanged' },
    CoercionType: { Text: 'text' },
    context: { ...base.office.context, mailbox },
  };
  /** Sets the selected item, giving it the attachment answers of `opts.contents`. */
  const select = (item: OfficeMailItem | null) => {
    if (item && opts.contents) {
      item.getAttachmentContentAsync ??= (id, callback) => {
        calls.contentReads.push(id);
        callback(opts.contents![id] ?? { status: 'failed', value: { format: '', content: '' }, error: { code: 9001, message: 'x' } });
      };
    }
    mailbox.item = item;
  };
  select(mailbox.item);
  /** Outlook reports a new selection (`ItemChanged`): `item` is already the new one when handlers run. */
  const change = (item: OfficeMailItem | null) => {
    select(item);
    for (const h of calls.handlers) h.handler({ type: h.type });
  };
  return { office, mailbox, calls, select, change };
}
