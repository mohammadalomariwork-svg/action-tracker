import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { catchError, distinctUntilChanged, of, switchMap, tap } from 'rxjs';
import { showErrorHere } from '../../../core/http/server-reason';
import { EmailLinkDetail, EmailLinkEntityType } from '../../../models/email-link.model';
import { EmailLinkService } from '../../../services/email-link.service';

/**
 * `<app-email-origin entityType="ActionItem" [entityId]>` (WO-2026-13 O-6, AM-3) — on the action item and project
 * pages: "Created from e-mail — <sender>, <date>" for each e-mail the record was created from through the Outlook
 * add-in, with "Show the e-mail text" (subject, sender, received, who added it, and the e-mail's text — always as
 * text, never as HTML). Draws nothing when the record has no e-mail link.
 *
 * One `GET /api/email-links` per record shown. A failed read draws nothing too and is claimed (`showErrorHere`), so no
 * toast: the line is extra information on a page that has already loaded, and most records have no e-mail.
 */
@Component({
  selector: 'app-email-origin',
  standalone: true,
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './email-origin.component.html',
  styleUrl: './email-origin.component.scss',
})
export class EmailOriginComponent {
  readonly entityType = input.required<EmailLinkEntityType>();
  readonly entityId = input.required<string | null | undefined>();

  private readonly service = inject(EmailLinkService);

  protected readonly links = signal<EmailLinkDetail[]>([]);
  private readonly openIds = signal<ReadonlySet<string>>(new Set());

  private readonly record = computed(() => ({ type: this.entityType(), id: this.entityId() ?? '' }));

  constructor() {
    toObservable(this.record)
      .pipe(
        distinctUntilChanged((a, b) => a.type === b.type && a.id === b.id),
        tap(() => {
          this.links.set([]);
          this.openIds.set(new Set());
        }),
        switchMap(({ type, id }) => !id ? of([]) : this.service.forRecord(type, id).pipe(
          catchError(err => {
            showErrorHere(err);
            return of([]);
          }),
        )),
        takeUntilDestroyed(),
      )
      .subscribe(links => this.links.set(links));
  }

  protected isOpen(link: EmailLinkDetail): boolean {
    return this.openIds().has(link.id);
  }

  protected toggle(link: EmailLinkDetail): void {
    const next = new Set(this.openIds());
    if (!next.delete(link.id)) next.add(link.id);
    this.openIds.set(next);
  }

  protected textId(link: EmailLinkDetail): string {
    return `email-origin-text-${link.id}`;
  }

  protected readonly sender = emailSenderLabel;
  protected readonly from = emailFromLabel;
}

/** The sender as the line names them: the display name, else the address, else "an unknown sender". */
export function emailSenderLabel(link: Pick<EmailLinkDetail, 'senderName' | 'senderEmail'>): string {
  return link.senderName?.trim() || link.senderEmail?.trim() || 'an unknown sender';
}

/** "Name (address)", the name alone, the address alone, or "Not known". */
export function emailFromLabel(link: Pick<EmailLinkDetail, 'senderName' | 'senderEmail'>): string {
  const name = link.senderName?.trim();
  const address = link.senderEmail?.trim();
  if (name && address && name.toLowerCase() !== address.toLowerCase()) return `${name} (${address})`;
  return name || address || 'Not known';
}
