import { HttpErrorResponse } from '@angular/common/http';
import { FormControl } from '@angular/forms';
import { EmailLinkRecord } from '../models/outlook-addin.models';
import { ATTACHMENT_NOT_A_FILE_MESSAGE, MailAttachment, OutlookEmail } from '../models/outlook-mail.models';
import { o3 } from '../testing/o3-fixtures';
import { o4 } from '../testing/o4-fixtures';
import { o5 } from '../testing/o5-fixtures';
import {
  answerLost, cleanSubject, duplicateMessage, duplicateOf, emailPayload, fileChoices, formatSize, newRecord, preferredWorkspace,
  rememberWorkspace, rememberedWorkspace, requiredText, shortDay, suggestionAddresses,
} from './convert-email';

function email(over: Partial<OutlookEmail> = {}): OutlookEmail {
  return {
    internetMessageId: '<m-1@ku-sample.invalid>',
    conversationId: 'conv-1',
    subject: 'RE: FW: Budget <review>',
    normalizedSubject: 'Budget <review>',
    sender: { name: 'Sara', email: 'sara@ku-sample.invalid' },
    to: [{ name: 'Mariam', email: 'mariam@ku-sample.invalid' }, { name: 'Sara again', email: 'SARA@ku-sample.invalid' }],
    cc: [{ name: '', email: 'office@ku-sample.invalid' }],
    receivedAt: '2026-12-09T06:42:00.000Z',
    bodyText: 'Hello',
    attachments: [],
    ...over,
  };
}

const file = (id: string, name: string, size: number, kind: MailAttachment['kind'] = 'file'): MailAttachment =>
  ({ id, name, size, extension: name.includes('.') ? name.slice(name.lastIndexOf('.')).toLowerCase() : '', kind });

describe('convert-email (WO-2026-13 O-5)', () => {
  it('the first field is the subject without RE: / FW:, else the subject', () => {
    expect(cleanSubject(email())).toBe('Budget <review>');
    expect(cleanSubject(email({ normalizedSubject: '  ' }))).toBe('RE: FW: Budget <review>');
  });

  it('the email block: message id always, the rest only when there is a value; the text is kept (AM-3)', () => {
    expect(emailPayload(email())).toEqual({
      internetMessageId: '<m-1@ku-sample.invalid>', conversationId: 'conv-1', subject: 'RE: FW: Budget <review>',
      senderName: 'Sara', senderEmail: 'sara@ku-sample.invalid', receivedAt: '2026-12-09T06:42:00.000Z', bodyText: 'Hello',
    });
    expect(emailPayload(email({ conversationId: null, sender: null, receivedAt: null, bodyText: null, subject: '' })))
      .toEqual({ internetMessageId: '<m-1@ku-sample.invalid>' });
    expect(Object.keys(emailPayload(email()))).not.toContain('attachEmailText');
  });

  it('suggestion addresses: sender first, each once whatever the case, at most 50', () => {
    expect(suggestionAddresses(email())).toEqual(['sara@ku-sample.invalid', 'mariam@ku-sample.invalid', 'office@ku-sample.invalid']);
    const many = Array.from({ length: 60 }, (_, i) => ({ name: '', email: `p${i}@ku-sample.invalid` }));
    expect(suggestionAddresses(email({ to: many, cc: [] })).length).toBe(50);
  });

  it('files: accepted types within the size limit can be ticked; the rest carry the reason (AM-3, decision 3)', () => {
    const limits = o3().contextAll.data.documents;
    const choices = fileChoices([
      file('a', 'Plan.PDF', 1000),
      file('b', 'Photo.png', 1000),
      file('c', 'Huge.pdf', limits.maxFileSizeBytes + 1),
      file('d', 'Exactly.pdf', limits.maxFileSizeBytes),
      file('e', 'Earlier thread', 500, 'item'),
      file('f', 'No extension', 500),
    ], limits);
    expect(choices.map(c => c.reason)).toEqual([
      null,
      'This file type is not accepted. Accepted: .pdf, .doc, .docx, .xls, .xlsx, .ppt, .pptx.',
      'Larger than 10 MB, the most a file may be.',
      null,
      ATTACHMENT_NOT_A_FILE_MESSAGE,
      'This file type is not accepted. Accepted: .pdf, .doc, .docx, .xls, .xlsx, .ppt, .pptx.',
    ]);
  });

  it('sizes', () => {
    expect(formatSize(1)).toBe('1 byte');
    expect(formatSize(900)).toBe('900 bytes');
    expect(formatSize(48_128)).toBe('47 KB');
    expect(formatSize(2_457_600)).toBe('2.3 MB');
    expect(formatSize(10_485_760)).toBe('10 MB');
    expect(formatSize(12_582_912)).toBe('12 MB');
  });

  it('duplicates (Q8): the newest record of the same type, with its code', () => {
    const links = o4().linksSome.data;
    expect(duplicateOf(links, 'ActionItem')!.code).toBe('ACT-142');
    expect(duplicateOf(links, 'Project')!.code).toBe('PRJ-2026-031');
    expect(duplicateOf([], 'Project')).toBeNull();
    expect(duplicateMessage(duplicateOf(links, 'ActionItem')!))
      .toBe('An action item was already created from this e-mail (ACT-142). Create another?');
    expect(duplicateMessage(duplicateOf(links, 'Project')!))
      .toBe('A project was already created from this e-mail (PRJ-2026-031). Create another?');
  });

  it('after a lost answer: a record of the type that was not there before, ids compared without case', () => {
    const before = o4().linksSome.data;
    const created = o5().linksAfterItem.data[0];
    expect(newRecord(before, [created, ...before], 'ActionItem')).toEqual(created);
    expect(newRecord(before, before, 'ActionItem')).toBeNull();
    expect(newRecord(before, [created, ...before], 'Project')).withContext('another type does not count').toBeNull();
    const sameUpper: EmailLinkRecord = { ...before[1], entityId: before[1].entityId.toUpperCase() };
    expect(newRecord(before, [sameUpper], 'ActionItem')).toBeNull();
  });

  it('a lost answer = no answer or a server failure; 503 and the refusals created nothing', () => {
    const e = (status: number) => new HttpErrorResponse({ status });
    expect(answerLost(e(0))).toBeTrue();
    expect(answerLost(e(500))).toBeTrue();
    expect(answerLost(e(502))).toBeTrue();
    expect(answerLost(e(504))).toBeTrue();
    for (const s of [400, 403, 404, 409, 422, 503]) expect(answerLost(e(s))).withContext(String(s)).toBeFalse();
  });

  it('the last workspace used: per user (any case) and kind; kept only while it is a target, else the only one', () => {
    const store = new Map<string, string>();
    const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => store.set(k, v) } as unknown as Storage;
    rememberWorkspace(storage, 'U-Pane', 'actionItem', 'ws-2');
    expect(rememberedWorkspace(storage, 'u-pane', 'actionItem')).toBe('ws-2');
    expect(rememberedWorkspace(storage, 'u-pane', 'project')).toBeNull();
    expect(rememberedWorkspace(storage, 'u-other', 'actionItem')).toBeNull();
    expect([...store.values()]).toEqual(['ws-2']);

    const two = o5().workspacesItem.data;
    const [ds, lib] = two.map(t => t.workspaceId);
    expect(preferredWorkspace(two, lib.toUpperCase())).toBe(lib);
    expect(preferredWorkspace(two, 'gone')).toBeNull();
    expect(preferredWorkspace(two, null)).toBeNull();
    expect(preferredWorkspace(o5().workspacesItemOne.data, null)).toBe(ds);
    expect(preferredWorkspace([], null)).toBeNull();

    const throwing = { getItem: () => { throw new Error('denied'); }, setItem: () => { throw new Error('denied'); } } as unknown as Storage;
    expect(() => rememberWorkspace(throwing, 'u', 'project', 'x')).not.toThrow();
    expect(rememberedWorkspace(throwing, 'u', 'project')).toBeNull();
  });

  it('a title or name of spaces is no title', () => {
    expect(requiredText(new FormControl('  '))).toEqual({ required: true });
    expect(requiredText(new FormControl(''))).toEqual({ required: true });
    expect(requiredText(new FormControl(null))).toEqual({ required: true });
    expect(requiredText(new FormControl(' x '))).toBeNull();
  });

  it('days', () => {
    expect(shortDay('2026-12-09T00:00:00.000Z')).toBe('9 Dec 2026');
    expect(shortDay('')).toBe('');
  });
});
