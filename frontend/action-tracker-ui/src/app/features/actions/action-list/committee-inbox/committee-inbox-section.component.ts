import { DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, Injector, OnInit, afterNextRender, computed, inject, output, signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';

import { showErrorHere } from '../../../../core/http/server-reason';
import { CommitteeInboxConvertResult, CommitteeInboxItem } from '../../../../models/committee-inbox.model';
import { CommitteeInboxService } from '../../../../services/committee-inbox.service';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import {
  DISMISS_REASON_MAX, INBOX_EXPANDED_UP_TO, actionLabel, meetingLabel,
} from '../../../../shared/utils/committee-inbox.util';
import { CommitteeConvertDrawerComponent, CommitteeRowGone } from './committee-convert-drawer.component';

type ListState = 'idle' | 'loading' | 'ready' | 'failed';

/** The line under the list after a row was handled: a sentence and, for a created item, a link to it. */
interface InboxNote {
  text: string;
  link?: { id: string; code: string };
}

/**
 * WO-2026-15 CM-2 — **From committees (n)** on My Actions: the committee actions the committees management system
 * sent to the signed-in person (CM-1), each with **Create action** (the convert drawer) and **Dismiss** (an optional
 * reason in the shared confirm dialog).
 *
 *  - One request when the page opens — `GET /api/committee-inbox/count` — and only for a holder of
 *    `ActionItems.Create` (the host wraps it in the permission directive; checked again here). Nothing in the inbox
 *    (or the inbox unreadable): nothing is drawn — the host is `display: contents`, so the page does not change.
 *  - Up to five rows: shown in full. More: a one-line banner until opened.
 *  - Not part of the My Actions stats cards. Their texts are shown as text, `dir="auto"`, never as HTML.
 */
@Component({
  selector: 'app-committee-inbox-section',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, ConfirmDialogComponent, CommitteeConvertDrawerComponent],
  templateUrl: './committee-inbox-section.component.html',
  styleUrl: './committee-inbox-section.component.scss',
})
export class CommitteeInboxSectionComponent implements OnInit {
  /** An action item was created from a committee action — the page reloads its lists and cards. */
  readonly converted = output<CommitteeInboxConvertResult>();

  private readonly inbox = inject(CommitteeInboxService);
  private readonly permissions = inject(PermissionStateService);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly dismissDialog = viewChild<ConfirmDialogComponent>('dismissDialog');

  protected readonly reasonMax = DISMISS_REASON_MAX;
  protected readonly expandedUpTo = INBOX_EXPANDED_UP_TO;
  protected readonly meetingLabel = meetingLabel;
  protected readonly actionLabel = actionLabel;

  /** Open rows (the count, then the list's total). */
  protected readonly total = signal(0);
  protected readonly expanded = signal(false);
  protected readonly items = signal<CommitteeInboxItem[]>([]);
  protected readonly listState = signal<ListState>('idle');
  protected readonly listError = signal<string | null>(null);
  protected readonly available = signal(true);
  private loadedPage = 0;

  private readonly openTexts = signal<ReadonlySet<number>>(new Set());
  protected readonly converting = signal<CommitteeInboxItem | null>(null);
  protected readonly dismissing = signal<CommitteeInboxItem | null>(null);
  /** The row the dialog names — kept while the dialog fades out after an answer. */
  protected readonly dismissShown = signal<CommitteeInboxItem | null>(null);
  protected readonly dismissReason = signal('');
  /** A row whose dismiss is on its way. */
  protected readonly busyRow = signal<number | null>(null);
  protected readonly note = signal<InboxNote | null>(null);
  /** A refusal of a dismiss, shown above the list (the row stays). */
  protected readonly rowError = signal<string | null>(null);

  /** A row was handled on this visit: the section stays (with its line) even when the inbox is now empty. */
  private readonly handled = signal(false);
  /** Drawn at all: something in the inbox, or a row handled on this visit. */
  protected readonly shown = computed(() => this.total() > 0 || this.handled());
  protected readonly bannerOnly = computed(() => !this.expanded() && this.total() > INBOX_EXPANDED_UP_TO);
  /** The dialog's own sentence; their text is shown under it with `dir="auto"` (projected), never inside it. */
  protected readonly dismissMessage =
    'It leaves your inbox without an action item. The committees system is told it was dismissed, with your reason.';

  ngOnInit(): void {
    // Created only for a holder of ActionItems.Create (the page's permission directive); the route answers 403 to anyone
    // else, so never ask without it.
    if (!this.permissions.hasPermission('ActionItems', 'Create')) return;
    this.inbox.count().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: c => {
        if (!c.available || c.count <= 0) return;
        this.total.set(c.count);
        if (c.count <= INBOX_EXPANDED_UP_TO) {
          this.expanded.set(true);
          this.load(1);
        }
      },
      // Extra information on a page that has loaded: a failure draws nothing and is not toasted.
      error: err => showErrorHere(err),
    });
  }

  // ── The list ──────────────────────────────────────────────────────────────────────────────────────────────────────

  protected expand(): void {
    this.expanded.set(true);
    if (this.listState() === 'idle' || this.listState() === 'failed') this.load(1);
    afterNextRender(() => document.getElementById('cmi-heading')?.focus(), { injector: this.injector });
  }

  protected collapse(): void {
    this.expanded.set(false);
    afterNextRender(() => document.getElementById('cmi-show')?.focus(), { injector: this.injector });
  }

  private load(page: number): void {
    this.listState.set('loading');
    this.listError.set(null);
    this.inbox.list(page).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.available.set(res.available);
        this.items.set(page === 1 ? res.items : [...this.items(), ...res.items.filter(r => !this.has(r.inboxId))]);
        this.total.set(res.totalCount);
        this.loadedPage = res.page;
        this.listState.set('ready');
      },
      error: err => {
        this.listState.set('failed');
        this.listError.set(showErrorHere(err) ?? 'The committee actions could not be loaded.');
      },
    });
  }

  protected more(): void {
    this.load(this.loadedPage + 1);
  }

  protected retry(): void {
    this.load(this.loadedPage ? this.loadedPage : 1);
  }

  protected isOpen(row: CommitteeInboxItem): boolean {
    return this.openTexts().has(row.inboxId);
  }

  protected toggleText(row: CommitteeInboxItem): void {
    const next = new Set(this.openTexts());
    if (!next.delete(row.inboxId)) next.add(row.inboxId);
    this.openTexts.set(next);
  }

  // ── Create action ─────────────────────────────────────────────────────────────────────────────────────────────────

  protected openConvert(row: CommitteeInboxItem): void {
    this.rowError.set(null);
    this.converting.set(row);
  }

  protected closeConvert(): void {
    const row = this.converting();
    this.converting.set(null);
    if (row) this.focus(`cmi-create-${row.inboxId}`);
  }

  protected onConverted(result: CommitteeInboxConvertResult): void {
    this.converting.set(null);
    const code = result.actionItem.actionId;
    this.leave(result.inboxId, {
      text: `${code} was created from the committee action and assigned to you.`,
      link: { id: result.actionItem.id, code },
    });
    this.converted.emit(result);
  }

  /** The row was converted or dismissed meanwhile, or is not the caller's any more: it leaves the list, with why. */
  protected onGone(gone: CommitteeRowGone): void {
    this.converting.set(null);
    this.leave(gone.inboxId, { text: gone.message }, gone.totalCount);
  }

  // ── Dismiss ───────────────────────────────────────────────────────────────────────────────────────────────────────

  protected askDismiss(row: CommitteeInboxItem): void {
    if (this.busyRow() !== null) return;
    this.rowError.set(null);
    this.dismissReason.set('');
    this.dismissing.set(row);
    this.dismissShown.set(row);
    this.dismissDialog()?.open();
  }

  protected onReasonInput(event: Event): void {
    this.dismissReason.set((event.target as HTMLInputElement).value);
  }

  protected onDismissConfirmed(confirmed: boolean): void {
    const row = this.dismissing();
    this.dismissing.set(null);
    if (!row) return;
    if (!confirmed) {
      this.focus(`cmi-dismiss-${row.inboxId}`);
      return;
    }
    this.busyRow.set(row.inboxId);
    this.inbox.dismiss(row.inboxId, this.dismissReason()).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.busyRow.set(null);
        this.leave(row.inboxId, { text: 'The committee action was dismissed.' });
      },
      error: (err: HttpErrorResponse) => {
        this.busyRow.set(null);
        const reason = showErrorHere(err) ?? 'The committee action could not be dismissed.';
        // 404: not in the caller's inbox; 409: converted or dismissed already — either way it is not open any more.
        if (err?.status === 404 || err?.status === 409) {
          this.leave(row.inboxId, { text: reason });
        } else {
          this.rowError.set(reason);
          this.focus(`cmi-dismiss-${row.inboxId}`);
        }
      },
    });
  }

  // ── Helpers ───────────────────────────────────────────────────────────────────────────────────────────────────────

  /** A row left the inbox: out of the list, the count down, the line said, focus on the next row (or the line). */
  private leave(inboxId: number, note: InboxNote, totalCount?: number): void {
    const before = this.items();
    const index = before.findIndex(r => r.inboxId === inboxId);
    const after = before.filter(r => r.inboxId !== inboxId);
    this.items.set(after);
    this.total.set(Math.max(0, totalCount ?? (index >= 0 ? this.total() - 1 : this.total())));
    this.handled.set(true);
    this.note.set(null);
    afterNextRender(() => this.note.set(note), { injector: this.injector });
    const next = after[Math.min(Math.max(index, 0), after.length - 1)];
    this.focus(next ? `cmi-create-${next.inboxId}` : 'cmi-heading');
  }

  private has(inboxId: number): boolean {
    return this.items().some(r => r.inboxId === inboxId);
  }

  private focus(id: string): void {
    afterNextRender(() => {
      const target = document.getElementById(id) as HTMLButtonElement | null;
      (target && !target.disabled ? target : document.getElementById('cmi-heading'))?.focus();
    }, { injector: this.injector });
  }
}
