import { NgZone } from '@angular/core';
import { TestBed, fakeAsync, flushMicrotasks, tick } from '@angular/core/testing';
import {
  ATTACHMENT_EMAIL_CHANGED_MESSAGE,
  ATTACHMENT_NOT_A_FILE_MESSAGE,
  ATTACHMENT_NOT_FOUND_MESSAGE,
  ATTACHMENT_UNREADABLE_MESSAGE,
  MailAttachmentError,
  MailReadState,
  OutlookEmail,
  contentReadable,
} from '../models/outlook-mail.models';
import { OfficeHostState } from '../models/outlook-addin.models';
import { fakeMailbox, readMessage } from '../testing/fake-mailbox';
import { OfficeGlobal, OfficeMailItem } from './office-js.types';
import { OfficeHostService } from './office-host.service';
import { BODY_READ_TIMEOUT_MS, OfficeOutlookMailService, base64ToBytes, extensionOf, unsupportedReason } from './outlook-mail.service';

function setup(office: OfficeGlobal | null, state: OfficeHostState = 'outlook') {
  const host = {
    ready: () => Promise.resolve(state),
    state: () => state,
    office: () => office,
  };
  TestBed.configureTestingModule({ providers: [OfficeOutlookMailService, { provide: OfficeHostService, useValue: host }] });
  return TestBed.inject(OfficeOutlookMailService);
}

const ready = (state: MailReadState): OutlookEmail => {
  if (state.kind !== 'ready') throw new Error(`expected ready, got ${state.kind}`);
  return state.email;
};

const rejection = async (promise: Promise<unknown>): Promise<MailAttachmentError> => {
  try {
    await promise;
  } catch (error) {
    return error as MailAttachmentError;
  }
  throw new Error('expected a rejection');
};

describe('OfficeOutlookMailService (WO-2026-13 O-4)', () => {
  it('outside Outlook there is no e-mail; Office.js that failed is a failure', async () => {
    expect(await setup(null, 'outside').read()).toEqual({ kind: 'no-host' });
    TestBed.resetTestingModule();
    expect(await setup(null, 'other-host').read()).toEqual({ kind: 'no-host' });
    TestBed.resetTestingModule();
    expect(await setup(null, 'unavailable').read()).toEqual({ kind: 'failed' });
  });

  it('nothing selected', async () => {
    expect(await setup(fakeMailbox({ item: null }).office).read()).toEqual({ kind: 'none' });
  });

  describe('items the add-in does not use', () => {
    const cases: [string, Partial<OfficeMailItem>, string][] = [
      ['an appointment', { itemType: 'appointment' }, 'not-message'],
      ['an e-mail being written (subject is an object)', { subject: { getAsync: () => {} } }, 'compose'],
      ['a meeting request', { itemClass: 'IPM.Schedule.Meeting.Request' }, 'meeting'],
      ['a meeting response', { itemClass: 'IPM.Schedule.Meeting.Resp.Pos' }, 'meeting'],
      ['a meeting cancellation, any case', { itemClass: 'ipm.schedule.meeting.canceled' }, 'meeting'],
      ['a message without a message id', { internetMessageId: '' }, 'no-message-id'],
      ['a message whose message id is blank', { internetMessageId: '   ' }, 'no-message-id'],
    ];
    for (const [name, over, reason] of cases) {
      it(name, async () => {
        const mail = setup(fakeMailbox({ item: readMessage(over) }).office);
        expect(await mail.read()).toEqual({ kind: 'unsupported', reason } as MailReadState);
      });
    }

    it('a custom note class is an e-mail', () => {
      expect(unsupportedReason(readMessage({ itemClass: 'IPM.Note.SMIME' }))).toBeNull();
    });
  });

  it('reads a received e-mail: subject, sender, recipients, received time, body as text, attachments without inline images', async () => {
    const coercions: string[] = [];
    const item = readMessage({
      conversationId: 4711,
      to: [{ displayName: 'Mariam Pane', emailAddress: 'mariam@ku-sample.invalid' }, { displayName: '', emailAddress: '' }],
      cc: [{ displayName: '', emailAddress: 'office@ku-sample.invalid' }],
      body: { getAsync: (coercion, callback) => { coercions.push(coercion); callback({ status: 'succeeded', value: 'Line 1\nLine 2' }); } },
      attachments: [
        { id: 'a1', name: 'Plan.V2.PDF', size: 2048, isInline: false, attachmentType: 'file' },
        { id: 'a2', name: 'logo.png', size: 900, isInline: true, attachmentType: 'file' },
        { id: 'a3', name: 'Earlier thread', size: 5000, isInline: false, attachmentType: 'item' },
        { id: 'a4', name: 'Shared deck.pptx', size: 0, isInline: false, attachmentType: 'cloud' },
      ],
    });
    const email = ready(await setup(fakeMailbox({ item }).office).read());
    expect(email).toEqual({
      internetMessageId: '<id-1@ku-sample.invalid>',
      conversationId: '4711',
      subject: 'RE: Budget <draft>',
      normalizedSubject: 'Budget <draft>',
      sender: { name: 'Sara Facilities', email: 'sara@ku-sample.invalid' },
      to: [{ name: 'Mariam Pane', email: 'mariam@ku-sample.invalid' }],
      cc: [{ name: '', email: 'office@ku-sample.invalid' }],
      receivedAt: '2026-12-09T06:42:00.000Z',
      bodyText: 'Line 1\nLine 2',
      attachments: [
        { id: 'a1', name: 'Plan.V2.PDF', size: 2048, extension: '.pdf', kind: 'file' },
        { id: 'a3', name: 'Earlier thread', size: 5000, extension: '', kind: 'item' },
        { id: 'a4', name: 'Shared deck.pptx', size: 0, extension: '.pptx', kind: 'cloud' },
      ],
    });
    expect(coercions).toEqual(['text']);
    expect(contentReadable(email)).toBeTrue();
  });

  it('the subject stands in when Outlook gives no normalised subject', async () => {
    const email = ready(await setup(fakeMailbox({ item: readMessage({ normalizedSubject: undefined }) }).office).read());
    expect(email.normalizedSubject).toBe('RE: Budget <draft>');
  });

  it('a protected e-mail: the body refused and the attachment list missing leave a usable e-mail whose content could not be read', async () => {
    const item = readMessage({
      body: { getAsync: (_c, callback) => callback({ status: 'failed', value: '', error: { code: 9002, message: 'x' } }) },
    });
    Object.defineProperty(item, 'attachments', { get: () => { throw new Error('protected'); } });
    const email = ready(await setup(fakeMailbox({ item }).office).read());
    expect(email.bodyText).toBeNull();
    expect(email.attachments).toBeNull();
    expect(email.subject).toBe('RE: Budget <draft>');
    expect(contentReadable(email)).toBeFalse();
  });

  it('a body that never comes is unreadable after the time-out', fakeAsync(() => {
    const item = readMessage({ body: { getAsync: () => { /* never answers */ } } });
    let state: MailReadState | null = null;
    void setup(fakeMailbox({ item }).office).read().then(s => (state = s));
    flushMicrotasks();
    tick(BODY_READ_TIMEOUT_MS - 1);
    expect(state).toBeNull();
    tick(1);
    flushMicrotasks();
    expect(ready(state!).bodyText).toBeNull();
  }));

  it('Outlook throwing on a basic property is a failure (Try again)', async () => {
    const item = readMessage();
    Object.defineProperty(item, 'from', { get: () => { throw new Error('host gone'); } });
    expect(await setup(fakeMailbox({ item }).office).read()).toEqual({ kind: 'failed' });
  });

  describe('ItemChanged', () => {
    it('registers once for Outlook\'s event and calls back inside Angular', async () => {
      const box = fakeMailbox();
      const mail = setup(box.office);
      const zone = TestBed.inject(NgZone);
      let inZone: boolean | null = null;
      const changes: number[] = [];
      expect(await mail.watch(() => { inZone = NgZone.isInAngularZone(); changes.push(1); })).toBeTrue();
      expect(await mail.watch(() => changes.push(2))).toBeTrue();
      expect(box.calls.handlers.map(h => h.type)).toEqual(['olkItemSelectedChanged']);
      zone.runOutsideAngular(() => box.change(readMessage({ internetMessageId: '<id-2@x.invalid>' })));
      expect(changes).toEqual([1]);
      expect(inZone).toBeTrue();
    });

    it('reports when Outlook refuses it, has no events, or the pane is not in Outlook', async () => {
      expect(await setup(fakeMailbox({ handlerRefused: true }).office).watch(() => {})).toBeFalse();
      TestBed.resetTestingModule();
      expect(await setup(fakeMailbox({ noHandlers: true }).office).watch(() => {})).toBeFalse();
      TestBed.resetTestingModule();
      expect(await setup(fakeMailbox().office, 'outside').watch(() => {})).toBeFalse();
    });
  });

  describe('readAttachment', () => {
    const pdf = btoa('%PDF-1.7 sample');
    const attachments = [
      { id: 'a1', name: 'Plan.pdf', size: 15, isInline: false, attachmentType: 'file' },
      { id: 'a2', name: 'Earlier thread', size: 5000, isInline: false, attachmentType: 'item' },
      { id: 'a3', name: 'Notes.docx', size: 10, isInline: false, attachmentType: 'file' },
      { id: 'a4', name: 'Odd.pdf', size: 10, isInline: false, attachmentType: 'file' },
    ];

    async function opened() {
      const box = fakeMailbox({
        item: readMessage({ attachments }),
        contents: {
          a1: { status: 'succeeded', value: { format: 'base64', content: pdf } },
          a3: { status: 'succeeded', value: { format: 'url', content: 'https://example.invalid/x' } },
          a4: { status: 'succeeded', value: { format: 'base64', content: '***not base64***' } },
        },
      });
      const mail = setup(box.office);
      const email = ready(await mail.read());
      return { box, mail, email };
    }

    it('gives a file as a File with its name, its content type and its bytes', async () => {
      const { mail, email, box } = await opened();
      const file = await mail.readAttachment(email, 'a1');
      expect(file.name).toBe('Plan.pdf');
      expect(file.type).toBe('application/pdf');
      expect(await file.text()).toBe('%PDF-1.7 sample');
      expect(box.calls.contentReads).toEqual(['a1']);
    });

    it('refuses what is not a file, without asking Outlook', async () => {
      const { mail, email, box } = await opened();
      expect((await rejection(mail.readAttachment(email, 'a2'))).message).toBe(ATTACHMENT_NOT_A_FILE_MESSAGE);
      expect(box.calls.contentReads).toEqual([]);
    });

    it('refuses content Outlook gives as a link, unreadable content, a failure and an unknown id', async () => {
      const { mail, email } = await opened();
      const a3 = await rejection(mail.readAttachment(email, 'a3'));
      expect(a3).toEqual(jasmine.any(MailAttachmentError));
      expect(a3.message).toBe(ATTACHMENT_NOT_A_FILE_MESSAGE);
      expect((await rejection(mail.readAttachment(email, 'a4'))).message).toBe(ATTACHMENT_UNREADABLE_MESSAGE);
      email.attachments!.push({ id: 'a5', name: 'Gone.pdf', size: 1, extension: '.pdf', kind: 'file' });
      expect((await rejection(mail.readAttachment(email, 'a5'))).message).toBe(ATTACHMENT_UNREADABLE_MESSAGE);
      expect((await rejection(mail.readAttachment(email, 'nope'))).message).toBe(ATTACHMENT_NOT_FOUND_MESSAGE);
    });

    it('refuses once another e-mail is selected (Outlook reads the selected item only)', async () => {
      const { mail, email, box } = await opened();
      box.select(readMessage({ internetMessageId: '<other@x.invalid>', attachments }));
      expect((await rejection(mail.readAttachment(email, 'a1'))).message).toBe(ATTACHMENT_EMAIL_CHANGED_MESSAGE);
      box.select(null);
      expect((await rejection(mail.readAttachment(email, 'a1'))).message).toBe(ATTACHMENT_EMAIL_CHANGED_MESSAGE);
      expect(box.calls.contentReads).toEqual([]);
    });
  });

  it('helpers: extension and base64', () => {
    expect(extensionOf('Plan.V2.PDF')).toBe('.pdf');
    expect(extensionOf('README')).toBe('');
    expect(extensionOf('.hidden')).toBe('');
    expect(extensionOf('trailing.')).toBe('');
    expect(Array.from(base64ToBytes('AAEC/w=='))).toEqual([0, 1, 2, 255]);
  });
});
