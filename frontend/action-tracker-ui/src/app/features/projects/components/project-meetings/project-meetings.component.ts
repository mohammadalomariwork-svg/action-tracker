import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, NgZone,
  afterNextRender, computed, effect, inject, input, output, signal, untracked, viewChild,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { Observable, Subscription, catchError, forkJoin, map, of } from 'rxjs';

import { ToastService } from '../../../../core/services/toast.service';
import { DocumentService } from '../../../../core/services/document.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ProjectMeetingService } from '../../../../services/project-meeting.service';
import {
  ProjectMeetingDetail, ProjectMeetingDuplicate, ProjectMeetingList, ProjectMeetingSummary,
} from '../../../../models/project-meeting.model';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { showErrorHere } from '../../../../core/http/server-reason';
import {
  MEETING_FILE_ACCEPT, MEETING_POLL_MS, MEETING_TITLE_MAX, MEETING_UPLOAD_CONFIDENTIAL, MEETING_UPLOAD_DESTINATION,
  meetingCountsLabel, meetingDayLabel, meetingFileProblem, meetingProgressLabel, meetingStatusLabel, meetingUploadTitle,
} from '../../../../shared/utils/project-meeting-rules.util';
import { formatFileSize } from '../../../../shared/utils/staged-files.util';

/** One processing row's refresh: the record, or why there is none. */
interface PollResult {
  id: string;
  meeting: ProjectMeetingDetail | null;
  /** 404: the meeting is no longer there (removed by someone else, or the project hidden). */
  gone: boolean;
}

/**
 * The project page's "Meetings" view (WO-2026-14 MM-4): the meetings read from minutes imported
 * to the project (MM-2), and the import itself.
 *
 * The list: meeting date, title and number, the status (Processing with the pages read, Ready for
 * review, Completed, Failed with the application's reason), the proposed / created counts, who
 * imported it, the minutes file (through the existing documents route).
 *
 * Every control follows a server flag plus the route's permission: Import — AI document parsing
 * on (`importEnabled`, read by the page from `GET /api/document-ai/status`) + the list's
 * `canImport` + `Projects.Edit`; Retry — the row's `canRetry` + `Projects.Edit` + the feature on;
 * Remove — the row's `canDelete` + `Projects.Edit`; the file — `Projects.View`. The whole view
 * needs `Projects.View`.
 *
 * The import dialog checks the file before sending it (`meetingFileProblem`, the server's own
 * sentences), says where the document goes (WO-2026-14 Q3) and shows the server's refusals in
 * place (`showErrorHere`). The duplicate answer (409 with who and when) becomes the shared
 * confirm dialog; confirming sends the file again with `confirmDuplicate`.
 *
 * A Processing row refreshes itself every 5 seconds (`GET …/meetings/{id}`) while the view is on
 * screen — shown, in a visible browser tab, scrolled into the window — and stops when it leaves
 * or the row's status changes (then the list is read again, in the server's order). Leaving the
 * view or the page cancels the timer and any request in flight.
 *
 * Text from the minutes (title, number, file and uploader names) is bound as text only, with
 * `dir="auto"` — never as HTML.
 *
 * MM-5: a meeting whose minutes have been read links to its review page
 * (`/projects/:projectId/meetings/:meetingId`) — "Review" while it waits for review and the list's
 * `canImport` says the caller may work on it, "Open" otherwise (the page is read-only then).
 */
@Component({
  selector: 'app-project-meetings',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, HasPermissionDirective, ConfirmDialogComponent],
  templateUrl: './project-meetings.component.html',
  styleUrl: './project-meetings.component.scss',
  host: {
    '(document:keydown.escape)': 'onEscape($event)',
    '(document:visibilitychange)': 'onVisibilityChange()',
  },
})
export class ProjectMeetingsComponent {
  readonly projectId = input.required<string>();
  /** AI document parsing is on (`GET /api/document-ai/status`); null = not known yet. */
  readonly importEnabled = input<boolean | null>(null);
  /** A notification's `?meeting=`: the row to bring into view and focus once the list is drawn. */
  readonly focusMeetingId = input<string | null>(null);

  /** The number of meetings after each load or change (the page keeps the view offered while there are some). */
  readonly countChange = output<number>();

  private readonly service    = inject(ProjectMeetingService);
  private readonly docSvc     = inject(DocumentService);
  private readonly toast      = inject(ToastService);
  private readonly permState  = inject(PermissionStateService);
  private readonly injector   = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly host       = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly zone       = inject(NgZone);

  private readonly duplicateDialog = viewChild<ConfirmDialogComponent>('duplicateDialog');
  private readonly removeDialog    = viewChild<ConfirmDialogComponent>('removeDialog');

  readonly accept = MEETING_FILE_ACCEPT;
  readonly titleMax = MEETING_TITLE_MAX;
  readonly destination = MEETING_UPLOAD_DESTINATION;
  readonly confidentialNote = MEETING_UPLOAD_CONFIDENTIAL;

  // ── State ───────────────────────────────────────────────────────────────
  readonly list       = signal<ProjectMeetingList | null>(null);
  readonly loading    = signal(true);
  readonly loadFailed = signal(false);
  readonly busyId     = signal<string | null>(null);
  /** A refused or failed retry / remove / download, shown on its row. */
  readonly rowErrors  = signal<ReadonlyMap<string, string>>(new Map());
  /** Said to screen readers when a row changes on its own (polite live region). */
  readonly announcement = signal('');
  /** A refresh of a processing row failed (other than 404): refreshing stops until "Refresh". */
  readonly pollFailed = signal(false);

  // The import dialog
  readonly dialogOpen  = signal(false);
  readonly file        = signal<File | null>(null);
  readonly title       = signal('');
  readonly tried       = signal(false);
  readonly uploading   = signal(false);
  readonly dialogError = signal<string | null>(null);
  readonly duplicate   = signal<ProjectMeetingDuplicate | null>(null);

  readonly pendingRemove = signal<ProjectMeetingSummary | null>(null);
  private  returnFocusTo: HTMLElement | null = null;

  // Whether the view is on screen: a visible browser tab, and the section inside the window.
  readonly pageVisible = signal(typeof document === 'undefined' || document.visibilityState !== 'hidden');
  readonly inView      = signal(true);
  private pollTimer: ReturnType<typeof setTimeout> | null = null;
  private pollSub: Subscription | null = null;
  private observer: IntersectionObserver | null = null;
  private focusedMeetingId: string | null = null;

  private readonly permissions = toSignal(this.permState.permissions$, { initialValue: [] });
  readonly canView = computed(() => { this.permissions(); return this.permState.hasPermission('Projects', 'View'); });
  readonly canEditPerm = computed(() => { this.permissions(); return this.permState.hasPermission('Projects', 'Edit'); });

  readonly items = computed(() => this.list()?.items ?? []);
  /** Manages the project: may import now, or would if the project were open. */
  readonly isManager = computed(() => !!this.list()?.canImport || !!this.list()?.closedReason);
  /** The Import button: the feature on, the server's flag, the route's permission. */
  readonly canImportNow = computed(() => this.importEnabled() === true && !!this.list()?.canImport && this.canEditPerm());
  readonly processingIds = computed(() => this.items().filter(m => m.status === 'processing').map(m => m.id));
  readonly shouldPoll = computed(() =>
    this.processingIds().length > 0 && this.pageVisible() && this.inView() && !this.pollFailed() && this.canView());

  readonly fileProblem = computed(() => {
    const f = this.file();
    if (!f) return this.tried() ? meetingFileProblem(null) : null;
    return meetingFileProblem(f);
  });

  readonly duplicateMessage = computed(() => {
    const d = this.duplicate();
    if (!d) return '';
    const at = new Date(d.uploadedAt);
    const when = isNaN(at.getTime()) ? '' : ` on ${at.toLocaleString('en-GB', { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' })}`;
    return `${d.uploadedByName} already imported this file to this project${when}. ` +
      'Import it again as a new meeting? Its actions would be proposed a second time.';
  });

  readonly removeMessage = computed(() => {
    const m = this.pendingRemove();
    return m
      ? `Remove the meeting "${m.title}"? Action items already created from it stay. The meeting and its proposed actions are no longer listed.`
      : '';
  });

  constructor() {
    effect(() => {
      this.projectId();
      if (!this.canView()) { this.loading.set(false); return; }
      untracked(() => { this.stopPoll(); this.pollFailed.set(false); this.focusedMeetingId = null; this.load(); });
    });

    // Refresh processing rows while the view is on screen; stop as soon as it is not, or nothing is processing.
    effect(() => {
      const poll = this.shouldPoll();
      untracked(() => poll ? this.schedulePoll() : this.stopPoll());
    });

    // A notification's meeting: bring it into view once, after the list is drawn.
    effect(() => {
      const id = this.focusMeetingId();
      const items = this.items();
      if (!id || this.focusedMeetingId === id || !items.some(m => m.id === id)) return;
      this.focusedMeetingId = id;
      untracked(() => afterNextRender(() => {
        const el = document.getElementById('mtg-' + id);
        el?.scrollIntoView({ block: 'center' });
        el?.focus({ preventScroll: true });
      }, { injector: this.injector }));
    });

    // Whether the section is inside the window (no observer in the browser: taken as always).
    if (typeof IntersectionObserver !== 'undefined') {
      this.observer = new IntersectionObserver(entries => {
        const last = entries[entries.length - 1];
        if (last) this.inView.set(last.isIntersecting);
      });
      this.observer.observe(this.host.nativeElement);
    }

    this.destroyRef.onDestroy(() => {
      this.stopPoll();
      this.observer?.disconnect();
      this.observer = null;
    });
  }

  // ── Loading ─────────────────────────────────────────────────────────────
  load(): void {
    this.loading.set(true);
    this.loadFailed.set(false);
    this.service.list(this.projectId())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: r => {
          this.list.set(r.data ?? null);
          this.loading.set(false);
          this.countChange.emit(r.data?.items?.length ?? 0);
        },
        error: () => { this.loading.set(false); this.loadFailed.set(true); },
      });
  }

  /** "Refresh" after a failed refresh: the list again, and refreshing resumes. */
  refresh(): void {
    this.pollFailed.set(false);
    this.load();
  }

  // ── Polling ─────────────────────────────────────────────────────────────
  /**
   * The wait runs outside Angular's zone, so a waiting refresh does not keep the page "busy"
   * (`whenStable`); the request itself runs inside it.
   */
  private schedulePoll(): void {
    if (this.pollTimer !== null || this.pollSub) return;
    this.pollTimer = this.zone.runOutsideAngular(() => setTimeout(() => this.zone.run(() => {
      this.pollTimer = null;
      this.pollOnce();
    }), MEETING_POLL_MS));
  }

  private stopPoll(): void {
    if (this.pollTimer !== null) {
      clearTimeout(this.pollTimer);
      this.pollTimer = null;
    }
    this.pollSub?.unsubscribe();
    this.pollSub = null;
  }

  private pollOnce(): void {
    if (!this.shouldPoll()) return;
    const projectId = this.projectId();
    const requests: Observable<PollResult>[] = this.processingIds().map(id =>
      this.service.get(projectId, id).pipe(
        map(r => ({ id, meeting: r.data ?? null, gone: false })),
        catchError((err: HttpErrorResponse) => {
          showErrorHere(err);   // a background refresh never toasts; the row says it instead
          if (err.status !== 404) this.pollFailed.set(true);
          return of({ id, meeting: null, gone: err.status === 404 });
        }),
      ));
    let answered = false;
    const sub = forkJoin(requests).subscribe(results => {
      answered = true;
      this.pollSub = null;
      this.applyPoll(results);
      if (this.shouldPoll()) this.schedulePoll();
    });
    if (!answered) this.pollSub = sub;   // still in flight: cancelled by stopPoll()
  }

  private applyPoll(results: PollResult[]): void {
    const list = this.list();
    if (!list) return;
    let reload = false;
    const said: string[] = [];
    const items = list.items.map(row => {
      const r = results.find(x => x.id === row.id);
      if (!r) return row;
      if (r.gone) { reload = true; return row; }
      if (!r.meeting) return row;
      const next = toSummary(r.meeting);
      if (next.status !== row.status) {
        reload = true;
        said.push(next.status === 'failed'
          ? `Reading the minutes "${next.title}" failed. ${next.failureMessage ?? ''}`.trim()
          : `The minutes "${next.title}" are ${meetingStatusLabel(next.status).toLowerCase()}.`);
      }
      return next;
    });
    this.list.set({ ...list, items });
    if (said.length) this.announcement.set(said.join(' '));
    if (reload) this.load();
  }

  onVisibilityChange(): void {
    this.pageVisible.set(document.visibilityState !== 'hidden');
  }

  // ── Import dialog ───────────────────────────────────────────────────────
  openImport(trigger: HTMLElement): void {
    this.returnFocusTo = trigger;
    this.file.set(null);
    this.title.set('');
    this.tried.set(false);
    this.uploading.set(false);
    this.dialogError.set(null);
    this.duplicate.set(null);
    this.dialogOpen.set(true);
    afterNextRender(() => this.focus('mtg-f-file'), { injector: this.injector });
  }

  closeImport(): void {
    if (this.uploading()) return;
    this.dialogOpen.set(false);
    this.duplicate.set(null);
    this.restoreFocus();
  }

  onFileChange(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.file.set(input.files?.[0] ?? null);
    this.dialogError.set(null);
  }

  onTitleInput(event: Event): void {
    this.title.set((event.target as HTMLInputElement).value);
  }

  submitImport(confirmDuplicate = false): void {
    if (!this.dialogOpen() || this.uploading()) return;
    this.tried.set(true);
    const file = this.file();
    if (!file || this.fileProblem()) {
      afterNextRender(() => this.focus('mtg-f-file'), { injector: this.injector });
      return;
    }
    this.uploading.set(true);
    this.dialogError.set(null);
    this.service.upload(this.projectId(), file, meetingUploadTitle(this.title()), confirmDuplicate).subscribe({
      next: r => {
        this.uploading.set(false);
        this.dialogOpen.set(false);
        this.duplicate.set(null);
        this.returnFocusTo = null;
        const meeting = r.data ? toSummary(r.data) : null;
        if (meeting) {
          const list = this.list() ?? { items: [], canImport: true };
          this.list.set({ ...list, items: [meeting, ...list.items.filter(m => m.id !== meeting.id)] });
          this.countChange.emit(this.items().length);
          this.pollFailed.set(false);
        }
        this.toast.success('Minutes imported. They are being read in the background — this list updates on its own.');
        afterNextRender(() => { if (!meeting || !this.focus('mtg-' + meeting.id)) this.focus('mtg-heading'); }, { injector: this.injector });
      },
      error: (err: HttpErrorResponse) => {
        this.uploading.set(false);
        const dup = duplicateOf(err);
        if (dup) {
          showErrorHere(err);
          this.duplicate.set(dup);
          // Focus the Import button first: the confirm dialog gives focus back to it after Escape.
          afterNextRender(() => { this.focus('mtg-import-submit'); this.duplicateDialog()?.open(); }, { injector: this.injector });
          return;
        }
        this.dialogError.set(uploadErrorText(err));
        if (err.status === 404 || err.status === 409) this.load();
        afterNextRender(() => this.focus('mtg-dialog-error'), { injector: this.injector });
      },
    });
  }

  onDuplicateAnswer(confirmed: boolean): void {
    if (!this.duplicate()) return;
    if (!confirmed) {
      this.duplicate.set(null);
      afterNextRender(() => this.focus('mtg-import-submit'), { injector: this.injector });
      return;
    }
    this.submitImport(true);
  }

  /**
   * Esc closes the import dialog. An Escape meant for a confirm dialog is left to it: Bootstrap has
   * already taken that dialog's `show` class away when the key reaches the document, so the key's
   * target (inside the modal) tells.
   */
  onEscape(event: Event): void {
    const target = event.target as Element | null;
    if (!this.dialogOpen() || this.uploading() || document.querySelector('.modal.show') || target?.closest?.('.modal')) return;
    event.preventDefault();
    this.closeImport();
  }

  /** Keeps Tab inside the open dialog. */
  trapTab(event: KeyboardEvent, panel: HTMLElement): void {
    if (event.key !== 'Tab') return;
    const focusable = Array.from(panel.querySelectorAll<HTMLElement>(
      'button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'));
    if (focusable.length === 0) return;
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
    else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
  }

  // ── Row actions ─────────────────────────────────────────────────────────
  /** Retry: the row's flag, the route's permission, and the feature on (the server answers 503 otherwise). */
  canRetry(m: ProjectMeetingSummary): boolean {
    return m.canRetry && this.importEnabled() === true;
  }

  retry(m: ProjectMeetingSummary): void {
    if (this.busyId()) return;
    this.busyId.set(m.id);
    this.setRowError(m.id, null);
    this.service.retry(this.projectId(), m.id).subscribe({
      next: r => {
        this.busyId.set(null);
        const list = this.list();
        if (list && r.data) {
          const next = toSummary(r.data);
          this.list.set({ ...list, items: list.items.map(x => x.id === next.id ? next : x) });
        }
        this.pollFailed.set(false);
        this.announcement.set(`The minutes "${m.title}" are being read again.`);
        afterNextRender(() => this.focus('mtg-' + m.id), { injector: this.injector });
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        this.setRowError(m.id, rowErrorText(err, 'The import could not be retried.'));
        if (err.status === 404 || err.status === 409) this.load();
      },
    });
  }

  askRemove(m: ProjectMeetingSummary, trigger: HTMLElement): void {
    this.pendingRemove.set(m);
    this.returnFocusTo = trigger;
    this.removeDialog()?.open();
  }

  onRemoveAnswer(confirmed: boolean): void {
    const m = this.pendingRemove();
    this.pendingRemove.set(null);
    if (!confirmed || !m) { this.restoreFocus(); return; }
    this.busyId.set(m.id);
    this.setRowError(m.id, null);
    this.service.delete(this.projectId(), m.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.returnFocusTo = null;
        const list = this.list();
        if (list) this.list.set({ ...list, items: list.items.filter(x => x.id !== m.id) });
        this.countChange.emit(this.items().length);
        this.toast.success('Meeting removed.');
        afterNextRender(() => this.focus('mtg-heading'), { injector: this.injector });
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        this.setRowError(m.id, rowErrorText(err, 'The meeting could not be removed.'));
        if (err.status === 404 || err.status === 409) this.load();
        this.restoreFocus();
      },
    });
  }

  download(m: ProjectMeetingSummary): void {
    if (!m.documentId) return;
    this.setRowError(m.id, null);
    this.docSvc.download(m.documentId).subscribe({
      next: blob => {
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = m.fileName || 'minutes';
        a.click();
        URL.revokeObjectURL(url);
      },
      error: (err: HttpErrorResponse) => {
        this.setRowError(m.id, rowErrorText(err, 'The minutes file could not be downloaded.'));
      },
    });
  }

  rowError(id: string): string | null {
    return this.rowErrors().get(id) ?? null;
  }

  private setRowError(id: string, text: string | null): void {
    const next = new Map(this.rowErrors());
    if (text) next.set(id, text); else next.delete(id);
    this.rowErrors.set(next);
  }

  // ── Words ───────────────────────────────────────────────────────────────
  statusLabel(m: ProjectMeetingSummary): string { return meetingStatusLabel(m.status); }
  progressLabel(m: ProjectMeetingSummary): string { return meetingProgressLabel(m); }
  countsLabel(m: ProjectMeetingSummary): string { return meetingCountsLabel(m); }
  dayLabel(m: ProjectMeetingSummary): string { return meetingDayLabel(m.meetingDate) ?? 'No meeting date'; }
  fileSize(file: File): string { return formatFileSize(file.size); }

  /** The share of pages read, 0–100; null until the service says how many pages there are. */
  progressPercent(m: ProjectMeetingSummary): number | null {
    const total = m.pagesTotal ?? 0;
    if (total <= 0) return null;
    return Math.round(Math.min(m.pagesDone ?? 0, total) / total * 100);
  }

  // ── Focus ───────────────────────────────────────────────────────────────
  private focus(id: string): boolean {
    const el = document.getElementById(id) as HTMLElement | null;
    if (!el || (el as HTMLButtonElement).disabled) return false;
    el.focus();
    return true;
  }

  private restoreFocus(): void {
    const target = this.returnFocusTo;
    this.returnFocusTo = null;
    if (target) afterNextRender(() => {
      if (document.contains(target) && !(target as HTMLButtonElement).disabled) target.focus();
      else this.focus('mtg-heading');
    }, { injector: this.injector });
  }
}

/** The list row of a meeting record (the summary fields of the detail answer). */
export function toSummary(d: ProjectMeetingDetail | ProjectMeetingSummary): ProjectMeetingSummary {
  return {
    id: d.id, projectId: d.projectId, title: d.title, meetingNumber: d.meetingNumber, meetingDate: d.meetingDate,
    status: d.status, failureMessage: d.failureMessage, uploadedByUserId: d.uploadedByUserId,
    uploadedByName: d.uploadedByName, createdAt: d.createdAt, readyAt: d.readyAt, completedAt: d.completedAt,
    pagesDone: d.pagesDone, pagesTotal: d.pagesTotal, proposedCount: d.proposedCount, createdCount: d.createdCount,
    skippedCount: d.skippedCount, documentId: d.documentId, fileName: d.fileName, canRetry: d.canRetry, canDelete: d.canDelete,
  };
}

/** The duplicate answer of an upload (Q12): a 409 whose `data` names the earlier import. */
function duplicateOf(err: HttpErrorResponse): ProjectMeetingDuplicate | null {
  const data = err?.status === 409 ? err.error?.data : null;
  return data && typeof data === 'object' && typeof data.meetingId === 'string' ? data as ProjectMeetingDuplicate : null;
}

/**
 * The upload's refusal in the dialog: the server's sentence for 400 / 403 / 409 / 429 / 503 (each
 * written for users); a 404 and anything else in the screen's own words.
 */
function uploadErrorText(err: HttpErrorResponse): string {
  const reason = showErrorHere(err);
  if (err.status === 404) return 'This project is no longer available to you.';
  if (err.status === 0) return 'The file could not be sent. Check your connection and try again.';
  if (reason && [400, 403, 409, 413, 429, 503].includes(err.status)) return reason;
  return 'The minutes could not be imported. Try again.';
}

/** A row action's refusal: the server's sentence for 403 / 409 / 429 / 503; a 404 and anything else in the screen's words. */
function rowErrorText(err: HttpErrorResponse, fallback: string): string {
  const reason = showErrorHere(err);
  if (err.status === 404) return 'This meeting is no longer there.';
  if (reason && [400, 403, 409, 429, 503].includes(err.status)) return reason;
  return fallback;
}
