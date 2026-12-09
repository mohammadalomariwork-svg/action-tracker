import { Component, computed, input, model } from '@angular/core';
import { OutlookAddinDocumentLimits, RecordFileRules } from '../models/outlook-addin.models';
import { MailAttachment } from '../models/outlook-mail.models';
import { FileChoice, fileChoices, formatSize } from './convert-email';

/**
 * WO-2026-13 O-5: the e-mail's files on a convert form.
 *
 * - A record that takes files (an action item): a check list with sizes. A file of a type the server refuses, over its
 *   size limit, or that is not a file (an attached e-mail, a cloud link) is listed disabled with the reason (AM-3,
 *   decision 3); once the record's cap is ticked, the others say so. Nothing is read from Outlook here — the form reads
 *   the ticked files at Create.
 * - A record that takes none (a project, AM-3 decision 2): the files as a list, with `sentence`.
 *
 * The limits are the server's (`GET /context`); the e-mail values are shown as text only.
 */
@Component({
  selector: 'app-addin-file-list',
  standalone: true,
  template: `
    <fieldset class="addin-fieldset" [id]="idPrefix()">
      <legend>Files from the e-mail</legend>
      @if (attachments() === null) {
        <p [id]="idPrefix() + '-unreadable'">The e-mail's files could not be read.</p>
      } @else if (!attachments()!.length) {
        <p [id]="idPrefix() + '-none'">The e-mail has no files.</p>
      } @else if (!rules().acceptsFiles) {
        <p class="addin-files__sentence" [id]="idPrefix() + '-sentence'">{{ sentence() }}</p>
        <ul class="addin-files" [id]="idPrefix() + '-list'">
          @for (a of attachments(); track a.id) {
            <li class="addin-files__row addin-files__row--plain">
              <span class="addin-files__name">{{ a.name || '(no name)' }}</span><span class="visually-hidden">, </span>
              <span class="addin-files__size">{{ size(a.size) }}</span>
            </li>
          }
        </ul>
      } @else {
        <ul class="addin-files" [id]="idPrefix() + '-list'">
          @for (c of choices(); track c.attachment.id; let i = $index) {
            <li class="addin-files__row" [class.is-off]="!!why(c)">
              <input type="checkbox" class="form-check-input" [id]="idPrefix() + '-' + i"
                     [checked]="isTicked(c)" [disabled]="disabled() || !!why(c)"
                     [attr.aria-describedby]="why(c) ? idPrefix() + '-' + i + '-why' : null"
                     (change)="toggle(c, $any($event.target).checked)" />
              <label [for]="idPrefix() + '-' + i">
                <span class="addin-files__name">{{ c.attachment.name || '(no name)' }}</span><span class="visually-hidden">, </span>
                <span class="addin-files__size">{{ size(c.attachment.size) }}</span>
              </label>
              @if (why(c); as reason) {
                <span class="addin-files__why" [id]="idPrefix() + '-' + i + '-why'">{{ reason }}</span>
              }
            </li>
          }
        </ul>
        <p class="addin-hint" [id]="idPrefix() + '-hint'">Only the files you tick are read from Outlook, when you press Create.</p>
      }
    </fieldset>
  `,
})
export class AddinFileListComponent {
  /** The e-mail's files (inline images left out); null when Outlook did not give the list. */
  readonly attachments = input.required<MailAttachment[] | null>();
  readonly limits = input.required<OutlookAddinDocumentLimits>();
  /** The record's own rules: whether it takes files and how many. */
  readonly rules = input.required<RecordFileRules>();
  /** The ticked attachments' ids, in the e-mail's order (two-way). */
  readonly ticked = model<string[]>([]);
  readonly disabled = input(false);
  readonly idPrefix = input('addin-files');
  /** Shown above the list when the record takes no files. */
  readonly sentence = input('');

  protected readonly choices = computed<FileChoice[]>(() => fileChoices(this.attachments() ?? [], this.limits()));

  private readonly capReached = computed(() => {
    const max = this.rules().maxFiles;
    return !!max && this.ticked().length >= max;
  });

  protected size(bytes: number): string {
    return formatSize(bytes);
  }

  protected isTicked(c: FileChoice): boolean {
    return this.ticked().includes(c.attachment.id);
  }

  /** Why this file cannot be ticked now, or null. */
  protected why(c: FileChoice): string | null {
    if (c.reason) return c.reason;
    if (this.capReached() && !this.isTicked(c)) return `At most ${this.rules().maxFiles} files per action item.`;
    return null;
  }

  protected toggle(c: FileChoice, checked: boolean): void {
    const id = c.attachment.id;
    const order = (this.attachments() ?? []).map(a => a.id);
    const next = checked ? [...new Set([...this.ticked(), id])] : this.ticked().filter(t => t !== id);
    this.ticked.set(order.filter(o => next.includes(o)));
  }
}
