import { Injectable, inject, signal } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { showErrorHere } from '../../../core/http/server-reason';
import { EmailLinkRecord } from '../models/outlook-addin.models';
import { ATTACHMENT_UNREADABLE_MESSAGE, MailAttachment, MailAttachmentError, OutlookEmail } from '../models/outlook-mail.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { OutlookAddinApiService } from '../services/outlook-addin-api.service';
import { OutlookMailService } from '../services/outlook-mail.service';
import { ConvertedType, answerLost, newRecord } from './convert-email';

/** One file of the result: attached, or not with the reason. */
export interface ResultFile {
  name: string;
  size: number;
  attached: boolean;
  reason: string | null;
}

/** What the result screen shows (O-5, form 4). */
export interface ConvertResultView {
  type: ConvertedType;
  code: string;
  title: string;
  /** Opens the record in the web app. */
  url: string;
  statusLabel: string;
  /** Each file ticked: what the server did with it, or why the pane could not send it. */
  files: ResultFile[];
  /** The description was longer than its limit and was cut (the whole text is kept on the e-mail link). */
  descriptionCut: boolean;
  /** The e-mail's text was longer than the server keeps. */
  emailTextCut: boolean;
  /** The answer was lost; the record was found among the e-mail's records — what became of its files is not known. */
  recovered: boolean;
}

/** How a Create ended. */
export type RunOutcome =
  | { kind: 'created'; view: ConvertResultView }
  /** The server refused (400 / 403 / 404 / 409 / 422 / 503): nothing was created. */
  | { kind: 'refused'; message: string }
  /** The answer was lost and the e-mail's records show nothing new: nothing was created. */
  | { kind: 'not-created' }
  /** The answer was lost and the records could not be read: whether it was created is not known. */
  | { kind: 'unknown' };

/**
 * WO-2026-13 O-5: the Create of a convert form, provided per form. Reads the e-mail's records first (the duplicate
 * notice, and the comparison after a lost answer); reads the ticked files from Outlook **only now**, one by one, with a
 * progress line; sends; and when the answer is lost reads the records again and says whether the record was created —
 * as the dashboard builder does for a lost save. Every failure is shown on the form (`showErrorHere`): no toast.
 */
@Injectable()
export class AddinConvertRunner {
  private readonly mail = inject(OutlookMailService);
  private readonly api = inject(OutlookAddinApiService);
  private readonly forms = inject(AddinFormState);

  /** The progress line while busy. */
  readonly progress = signal<string | null>(null);
  readonly busy = signal(false);

  start(text: string): void {
    this.busy.set(true);
    this.forms.setBusy(true);
    this.progress.set(text);
  }

  stop(): void {
    this.busy.set(false);
    this.forms.setBusy(false);
    this.progress.set(null);
  }

  /** The records made from the e-mail so far (newest first), or null when they could not be read. */
  async records(email: OutlookEmail): Promise<EmailLinkRecord[] | null> {
    try {
      return await firstValueFrom(this.api.links(email.internetMessageId));
    } catch (err) {
      showErrorHere(err);
      return null;
    }
  }

  /** The ticked files' content from Outlook, in order; a file Outlook does not give is reported, never fatal (Q9). */
  async readFiles(email: OutlookEmail, attachments: readonly MailAttachment[]): Promise<{ files: File[]; unread: ResultFile[] }> {
    const files: File[] = [];
    const unread: ResultFile[] = [];
    for (const [i, attachment] of attachments.entries()) {
      this.progress.set(`Reading file ${i + 1} of ${attachments.length} from Outlook: ${attachment.name}…`);
      try {
        files.push(await this.mail.readAttachment(email, attachment.id));
      } catch (err) {
        unread.push({
          name: attachment.name,
          size: attachment.size,
          attached: false,
          reason: err instanceof MailAttachmentError ? err.message : ATTACHMENT_UNREADABLE_MESSAGE,
        });
      }
    }
    return { files, unread };
  }

  /**
   * Sends the conversion. `before` = the records read before Create (null when they could not be read): after a lost
   * answer, a record of `type` that was not among them is the one this Create made.
   */
  async send<T>(
    type: ConvertedType,
    request: Observable<T>,
    email: OutlookEmail,
    before: readonly EmailLinkRecord[] | null,
    toView: (result: T) => ConvertResultView,
    recoveredView: (record: EmailLinkRecord) => ConvertResultView,
  ): Promise<RunOutcome> {
    this.progress.set('Sending to KUmmand Center…');
    try {
      return { kind: 'created', view: toView(await firstValueFrom(request)) };
    } catch (err) {
      if (!answerLost(err)) {
        const what = type === 'Project' ? 'The project' : 'The action item';
        return { kind: 'refused', message: showErrorHere(err) ?? `${what} could not be created.` };
      }
      showErrorHere(err);
      this.progress.set('The answer was lost. Checking whether it was created…');
      const after = await this.records(email);
      if (!after || !before) return { kind: 'unknown' };
      const made = newRecord(before, after, type);
      return made ? { kind: 'created', view: recoveredView(made) } : { kind: 'not-created' };
    }
  }
}

/** The form's sentence for an outcome that is not a created record. */
export function outcomeMessage(outcome: RunOutcome, type: ConvertedType): string {
  const what = type === 'Project' ? 'the project' : 'the action item';
  switch (outcome.kind) {
    case 'refused': return outcome.message;
    case 'not-created':
      return 'Nothing was created: the request failed before KUmmand Center could save it. Your entries are still here — press Create again.';
    case 'unknown':
      return `Could not tell whether ${what} was created: KUmmand Center cannot be reached. Your entries are still here. ` +
        'Before you press Create again, go back to the e-mail and look under “Already in KUmmand Center”.';
    case 'created': return '';
  }
}

/** The result of a record found among the e-mail's records after a lost answer. */
export function recoveredResult(record: EmailLinkRecord): ConvertResultView {
  return {
    type: record.entityType,
    code: record.code,
    title: record.title,
    url: record.url,
    statusLabel: record.statusLabel,
    files: [],
    descriptionCut: false,
    emailTextCut: false,
    recovered: true,
  };
}
