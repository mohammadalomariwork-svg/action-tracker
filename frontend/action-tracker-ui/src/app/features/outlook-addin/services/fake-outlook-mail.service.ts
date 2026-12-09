import { Injectable, signal } from '@angular/core';
import {
  ATTACHMENT_EMAIL_CHANGED_MESSAGE,
  ATTACHMENT_NOT_A_FILE_MESSAGE,
  ATTACHMENT_NOT_FOUND_MESSAGE,
  MailAttachment,
  MailAttachmentError,
  MailReadState,
  OutlookEmail,
} from '../models/outlook-mail.models';
import { OutlookMailService, contentTypeFor } from './outlook-mail.service';

/** The sample e-mails of a development build (`?mock=1`) and of the specs. */
export type MailSampleKey =
  | 'standard'
  | 'second'
  | 'protected'
  | 'meeting'
  | 'compose'
  | 'no-message-id'
  | 'appointment'
  | 'none'
  | 'failure';

export const MAIL_SAMPLE_LABELS: Record<MailSampleKey, string> = {
  standard: 'E-mail with attachments',
  second: 'Another e-mail, no attachments',
  protected: 'Protected e-mail (content unreadable)',
  meeting: 'Meeting request',
  compose: 'E-mail being written',
  'no-message-id': 'E-mail without a message id',
  appointment: 'Calendar appointment',
  none: 'Nothing selected',
  failure: 'Outlook does not answer',
};

const file = (id: string, name: string, size: number, kind: MailAttachment['kind'] = 'file'): MailAttachment => ({
  id,
  name,
  size,
  extension: name.lastIndexOf('.') > 0 ? name.slice(name.lastIndexOf('.')).toLowerCase() : '',
  kind,
});

/** Sample e-mails. Addresses use the reserved `.invalid` domain: nobody real. */
function sampleEmail(key: 'standard' | 'second' | 'protected'): OutlookEmail {
  switch (key) {
    case 'standard':
      return {
        internetMessageId: '<sample-standard-0001@ku-sample.invalid>',
        conversationId: 'AAQkSAMPLE-standard',
        subject: 'RE: FW: Library wing refit — revised floor plan <phase 2>',
        normalizedSubject: 'Library wing refit — revised floor plan <phase 2>',
        sender: { name: 'Sara Facilities', email: 'sara.facilities@ku-sample.invalid' },
        to: [{ name: 'Mariam Pane', email: 'mariam.pane@ku-sample.invalid' }],
        cc: [
          { name: 'Omar Planning', email: 'omar.planning@ku-sample.invalid' },
          { name: '', email: 'library.office@ku-sample.invalid' },
        ],
        receivedAt: '2026-12-09T06:42:00.000Z',
        bodyText:
          'Dear Mariam,\n\nPlease find attached the revised floor plan for phase 2 and the cost sheet.\n' +
          'Could your team confirm the furniture list by 17 December?\n\n<b>Not HTML</b> — shown as text.\n\nRegards,\nSara',
        attachments: [
          file('att-1', 'Floor plan phase 2.pdf', 2_457_600),
          file('att-2', 'Cost sheet.xlsx', 48_128),
          file('att-3', 'Site photo.png', 1_310_720),
          file('att-4', 'Large drawing set.pdf', 12_582_912),
          file('att-5', 'Earlier thread', 35_840, 'item'),
        ],
      };
    case 'second':
      return {
        internetMessageId: '<sample-second-0002@ku-sample.invalid>',
        conversationId: 'AAQkSAMPLE-second',
        subject: 'Committee minutes — follow-up items',
        normalizedSubject: 'Committee minutes — follow-up items',
        sender: { name: 'Omar Planning', email: 'omar.planning@ku-sample.invalid' },
        to: [{ name: 'Mariam Pane', email: 'mariam.pane@ku-sample.invalid' }],
        cc: [],
        receivedAt: '2026-12-08T11:15:00.000Z',
        bodyText: 'Three follow-up items from today\'s committee are listed below.',
        attachments: [],
      };
    case 'protected':
      return {
        internetMessageId: '<sample-protected-0003@ku-sample.invalid>',
        conversationId: 'AAQkSAMPLE-protected',
        subject: 'Confidential: budget review',
        normalizedSubject: 'Confidential: budget review',
        sender: { name: 'Finance Office', email: 'finance@ku-sample.invalid' },
        to: [{ name: 'Mariam Pane', email: 'mariam.pane@ku-sample.invalid' }],
        cc: [],
        receivedAt: '2026-12-07T08:00:00.000Z',
        bodyText: null,
        attachments: null,
      };
  }
}

function sampleState(key: MailSampleKey): MailReadState {
  switch (key) {
    case 'standard':
    case 'second':
    case 'protected':
      return { kind: 'ready', email: sampleEmail(key) };
    case 'meeting': return { kind: 'unsupported', reason: 'meeting' };
    case 'compose': return { kind: 'unsupported', reason: 'compose' };
    case 'no-message-id': return { kind: 'unsupported', reason: 'no-message-id' };
    case 'appointment': return { kind: 'unsupported', reason: 'not-message' };
    case 'none': return { kind: 'none' };
    case 'failure': return { kind: 'failed' };
  }
}

/**
 * WO-2026-13 O-4: sample e-mails behind {@link OutlookMailService} — for the specs and, in a development build only, for
 * running the pane in a plain browser tab (`?mock=1`). {@link select} plays Outlook's `ItemChanged`.
 */
@Injectable()
export class FakeOutlookMailService extends OutlookMailService {
  readonly isSample = true;

  /** The selected sample. */
  readonly selected = signal<MailSampleKey>('standard');

  /** How long a read takes, so the loading state can be seen (0 in specs). */
  delayMs = 250;

  /** Reads so far (specs). */
  reads = 0;

  private listener: (() => void) | null = null;

  read(): Promise<MailReadState> {
    this.reads++;
    const state = sampleState(this.selected());
    return new Promise(resolve => setTimeout(() => resolve(state), this.delayMs));
  }

  watch(onChange: () => void): Promise<boolean> {
    this.listener ??= onChange;
    return Promise.resolve(true);
  }

  /** Selects another sample, as the user selecting another item in Outlook does. */
  select(key: MailSampleKey): void {
    this.selected.set(key);
    this.listener?.();
  }

  async readAttachment(email: OutlookEmail, attachmentId: string): Promise<File> {
    const attachment = email.attachments?.find(a => a.id === attachmentId);
    if (!attachment) throw new MailAttachmentError(ATTACHMENT_NOT_FOUND_MESSAGE);
    if (attachment.kind !== 'file') throw new MailAttachmentError(ATTACHMENT_NOT_A_FILE_MESSAGE);
    const current = sampleState(this.selected());
    if (current.kind !== 'ready' || current.email.internetMessageId !== email.internetMessageId) {
      throw new MailAttachmentError(ATTACHMENT_EMAIL_CHANGED_MESSAGE);
    }
    // A small stand-in body: the sample's size is what the pane shows; the content is never a real document.
    const text = `Sample attachment ${attachment.name} of ${email.internetMessageId}`;
    return new File([text], attachment.name, { type: contentTypeFor(attachment.extension) });
  }
}
