import {
  ChangeDetectionStrategy, Component, DestroyRef, Injector,
  afterNextRender, computed, effect, inject, input, output, signal, untracked, viewChild,
} from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';

import { ToastService } from '../../../../core/services/toast.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ProjectStatusUpdateService } from '../../../../services/project-status-update.service';
import {
  ProjectStatusUpdate, ProjectStatusUpdateList, ProjectStatusUpdateState,
} from '../../../../models/project-status-update.model';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { showErrorHere } from '../../../../core/http/server-reason';
import { todayInTimeZone } from '../../../../shared/utils/actual-dates.util';
import {
  STATUS_UPDATE_FIELDS, StatusUpdateTextField, daysAgoLabel, statusUpdateProblems, toStatusUpdateInput, trimmedLength,
} from '../../../../shared/utils/project-status-update-rules.util';

type Texts = Record<StatusUpdateTextField, string>;
const EMPTY_TEXTS: Texts = { done: '', next: '', blockers: '', headlineIssue: '', askOfSponsor: '' };

/**
 * Project status updates (WO-2026-12 F-2) — the project page's "Status updates" view.
 *
 * Latest submitted update on top, the earlier ones below it (history), the caller's own
 * draft above both. The compose form (report date + Done / Next / Blockers / Headline issue /
 * Ask of the sponsor) has Save draft and Submit; Submit asks for confirmation — a submitted
 * update cannot be changed or deleted by anyone (the API answers 409). One draft per person:
 * while the caller has one, the form gives way to it (Edit / Submit / Delete).
 *
 * Every control follows a server flag plus the route's policy: the form and the draft
 * buttons `canWrite` + `Projects.Edit`; "Request status update" `canRequestStatusUpdate` +
 * `Projects.View`, disabled until `nextRequestAllowedAt`. Texts are shown as text only.
 * `stateChange` hands the page the project's new state (stale badge) after a submit or a request.
 */
@Component({
  selector: 'app-project-status-updates',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, NgTemplateOutlet, HasPermissionDirective, ConfirmDialogComponent],
  templateUrl: './project-status-updates.component.html',
  styleUrl: './project-status-updates.component.scss',
})
export class ProjectStatusUpdatesComponent {
  readonly projectId  = input.required<string>();
  /** The workspace calendar's time zone (IANA) — "today" for the report date. Null = UTC. */
  readonly timeZoneId = input<string | null>(null);

  /** The project's reporting state after a load, a submit or a request. */
  readonly stateChange = output<ProjectStatusUpdateState>();

  private readonly service    = inject(ProjectStatusUpdateService);
  private readonly toast      = inject(ToastService);
  private readonly permState  = inject(PermissionStateService);
  private readonly injector   = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);

  private readonly submitDialog  = viewChild<ConfirmDialogComponent>('submitDialog');
  private readonly deleteDialog  = viewChild<ConfirmDialogComponent>('deleteDialog');
  private readonly requestDialog = viewChild<ConfirmDialogComponent>('requestDialog');

  readonly fields = STATUS_UPDATE_FIELDS;

  // ── State ───────────────────────────────────────────────────────────────
  readonly list       = signal<ProjectStatusUpdateList | null>(null);
  readonly loading    = signal(true);
  readonly loadFailed = signal(false);
  /** 'draft' / 'submit' while the form is saving. */
  readonly saving     = signal<'draft' | 'submit' | null>(null);
  /** Id of the draft whose action is in flight. */
  readonly busyId     = signal<string | null>(null);
  readonly requesting = signal(false);

  /** Form values; an empty report date means "today". */
  readonly reportDate = signal('');
  readonly texts      = signal<Texts>({ ...EMPTY_TEXTS });
  /** Problems are shown after the first save attempt (and then live). */
  readonly triedSave  = signal(false);
  /** The server's refusal of the last save, shown in the form. */
  readonly formError  = signal<string | null>(null);
  readonly requestError = signal<string | null>(null);
  /** The draft being edited in place of its text; null = the new-update form. */
  readonly editingId  = signal<string | null>(null);

  readonly pendingSubmit = signal<'new' | ProjectStatusUpdate | null>(null);
  readonly pendingDelete = signal<ProjectStatusUpdate | null>(null);
  private  returnFocusTo: HTMLElement | null = null;
  /** Re-read on every load / request, for "may ask again after". */
  private readonly now = signal(Date.now());

  readonly items     = computed(() => this.list()?.items ?? []);
  readonly myDraft   = computed(() => this.items().find(u => u.isDraft) ?? null);
  readonly submitted = computed(() => this.items().filter(u => !u.isDraft));
  readonly latest    = computed(() => this.submitted()[0] ?? null);
  readonly history   = computed(() => this.submitted().slice(1));

  private readonly permissions = toSignal(this.permState.permissions$, { initialValue: [] });
  readonly canView = computed(() => { this.permissions(); return this.permState.hasPermission('Projects', 'View'); });

  readonly today = computed(() => todayInTimeZone(this.timeZoneId()));
  readonly effectiveDate = computed(() => this.reportDate() || this.today());
  readonly problems = computed(() =>
    statusUpdateProblems(toStatusUpdateInput(this.effectiveDate(), this.texts()), this.today()));
  readonly shownProblems = computed(() => this.triedSave() ? this.problems() : []);

  /** While a request made in the last 24 hours blocks a new one. */
  readonly requestBlockedUntil = computed(() => {
    const until = this.list()?.nextRequestAllowedAt;
    return until && Date.parse(until) > this.now() ? until : null;
  });
  readonly lastUpdateAgo = computed(() => daysAgoLabel(this.list()?.daysSinceStatusUpdate));

  readonly submitMessage = 'Submit this status update? Everyone who can see this project will see it, ' +
    'and it cannot be changed or deleted afterwards — by anyone.';
  readonly requestMessage = 'Ask the project managers for a status update? They get a notification in the app ' +
    'and an e-mail. A project can be asked once in 24 hours.';

  constructor() {
    effect(() => {
      this.projectId();
      if (!this.canView()) { this.loading.set(false); return; }
      untracked(() => this.load());
    });
  }

  // ── Loading ─────────────────────────────────────────────────────────────
  load(): void {
    this.loading.set(true);
    this.loadFailed.set(false);
    this.service.list(this.projectId())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: r => { this.setList(r.data ?? null); this.loading.set(false); },
        error: () => { this.loading.set(false); this.loadFailed.set(true); },
      });
  }

  private setList(list: ProjectStatusUpdateList | null): void {
    this.now.set(Date.now());
    this.list.set(list);
    if (list) this.stateChange.emit(stateOf(list));
  }

  /** Applies a state answer (request) to the loaded list. */
  private setState(state: ProjectStatusUpdateState): void {
    const current = this.list();
    if (current) this.setList({ ...current, ...state });
    else this.stateChange.emit(state);
  }

  // ── Form ────────────────────────────────────────────────────────────────
  setText(key: StatusUpdateTextField, event: Event): void {
    const value = (event.target as HTMLInputElement | HTMLTextAreaElement).value;
    this.texts.set({ ...this.texts(), [key]: value });
    this.formError.set(null);
  }

  setReportDate(event: Event): void {
    this.reportDate.set((event.target as HTMLInputElement).value);
    this.formError.set(null);
  }

  length(key: StatusUpdateTextField): number {
    return trimmedLength(this.texts()[key]);
  }

  private resetForm(): void {
    this.reportDate.set('');
    this.texts.set({ ...EMPTY_TEXTS });
    this.triedSave.set(false);
    this.formError.set(null);
  }

  /** True when the form may be sent; otherwise shows the problems and focuses them. */
  private ready(): boolean {
    this.triedSave.set(true);
    if (this.problems().length === 0) return true;
    afterNextRender(() => this.focus('psu-problems'), { injector: this.injector });
    return false;
  }

  saveDraft(): void {
    if (this.saving() || !this.ready()) return;
    const id = this.editingId();
    if (id) this.saveEdit(id); else this.create(false);
  }

  askSubmitNew(trigger: HTMLElement): void {
    if (this.saving() || !this.ready()) return;
    this.pendingSubmit.set('new');
    this.returnFocusTo = trigger;
    this.submitDialog()?.open();
  }

  private create(submit: boolean): void {
    this.saving.set(submit ? 'submit' : 'draft');
    this.formError.set(null);
    this.service.create(this.projectId(), { ...toStatusUpdateInput(this.effectiveDate(), this.texts()), submit })
      .subscribe({
        next: r => {
          this.saving.set(null);
          this.resetForm();
          this.returnFocusTo = null;
          this.toast.success(submit ? 'Status update submitted.' : 'Draft saved. Only you can see it.');
          this.load();
          const target = submit ? 'psu-latest' : `psu-entry-${r?.data?.id}`;
          this.focusAfterLoad(target);
        },
        error: (err: HttpErrorResponse) => {
          this.saving.set(null);
          this.formFailed(err, submit ? 'The status update could not be submitted.' : 'The draft could not be saved.');
          this.restoreFocus();
        },
      });
  }

  // ── Draft ───────────────────────────────────────────────────────────────
  startEdit(u: ProjectStatusUpdate): void {
    this.editingId.set(u.id);
    this.reportDate.set((u.reportDate ?? '').slice(0, 10));
    this.texts.set({
      done: u.done ?? '', next: u.next ?? '', blockers: u.blockers ?? '',
      headlineIssue: u.headlineIssue ?? '', askOfSponsor: u.askOfSponsor ?? '',
    });
    this.triedSave.set(false);
    this.formError.set(null);
    afterNextRender(() => this.focus('psu-report-date'), { injector: this.injector });
  }

  cancelEdit(): void {
    const id = this.editingId();
    this.editingId.set(null);
    this.resetForm();
    afterNextRender(() => this.focus(`psu-editbtn-${id}`), { injector: this.injector });
  }

  private saveEdit(id: string): void {
    this.saving.set('draft');
    this.formError.set(null);
    this.service.update(this.projectId(), id, toStatusUpdateInput(this.effectiveDate(), this.texts())).subscribe({
      next: () => {
        this.saving.set(null);
        this.editingId.set(null);
        this.resetForm();
        this.toast.success('Draft updated.');
        this.load();
        this.focusAfterLoad(`psu-editbtn-${id}`);
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(null);
        this.formFailed(err, 'The draft could not be saved.');
      },
    });
  }

  askSubmitDraft(u: ProjectStatusUpdate, trigger: HTMLElement): void {
    this.pendingSubmit.set(u);
    this.returnFocusTo = trigger;
    this.submitDialog()?.open();
  }

  onSubmitConfirmed(confirmed: boolean): void {
    const pending = this.pendingSubmit();
    this.pendingSubmit.set(null);
    if (!confirmed || !pending) { this.restoreFocus(); return; }
    if (pending === 'new') { this.create(true); return; }

    this.busyId.set(pending.id);
    this.service.submit(this.projectId(), pending.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.returnFocusTo = null;
        this.toast.success('Status update submitted.');
        this.load();
        this.focusAfterLoad('psu-latest');
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        this.actionFailed(err, 'The status update could not be submitted.');
        this.restoreFocus();
      },
    });
  }

  askDelete(u: ProjectStatusUpdate, trigger: HTMLElement): void {
    this.pendingDelete.set(u);
    this.returnFocusTo = trigger;
    this.deleteDialog()?.open();
  }

  onDeleteConfirmed(confirmed: boolean): void {
    const u = this.pendingDelete();
    this.pendingDelete.set(null);
    if (!confirmed || !u) { this.restoreFocus(); return; }

    this.busyId.set(u.id);
    this.service.delete(this.projectId(), u.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.returnFocusTo = null;
        if (this.editingId() === u.id) { this.editingId.set(null); this.resetForm(); }
        this.toast.success('Draft deleted.');
        this.load();
        this.focusAfterLoad('psu-report-date', 'psu-heading');
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        this.actionFailed(err, 'The draft could not be deleted.');
        this.restoreFocus();
      },
    });
  }

  // ── Request status update ───────────────────────────────────────────────
  askRequest(trigger: HTMLElement): void {
    if (this.requesting() || this.requestBlockedUntil()) return;
    this.requestError.set(null);
    this.returnFocusTo = trigger;
    this.requestDialog()?.open();
  }

  onRequestConfirmed(confirmed: boolean): void {
    if (!confirmed) { this.restoreFocus(); return; }
    this.requesting.set(true);
    this.service.request(this.projectId()).subscribe({
      next: r => {
        this.requesting.set(false);
        if (r?.data) this.setState(r.data); else this.load();
        this.toast.success('Status update requested. The project managers have been notified.');
        this.returnFocusTo = null;
        afterNextRender(() => this.focus('psu-request-note') || this.focus('psu-heading'), { injector: this.injector });
      },
      error: (err: HttpErrorResponse) => {
        this.requesting.set(false);
        // Shown next to the button (a 409 names when a new request is possible).
        this.requestError.set(showErrorHere(err) ?? 'The request could not be sent.');
        if (err.status === 409 || err.status === 403) this.load();
        this.restoreFocus();
      },
    });
  }

  // ── Errors ──────────────────────────────────────────────────────────────
  /** A refused save: the server's reason in the form; a 409 / 404 also reloads the list. */
  private formFailed(err: HttpErrorResponse, fallback: string): void {
    this.formError.set(showErrorHere(err) ?? fallback);
    if (err.status === 409 || err.status === 404) {
      if (err.status === 404 || this.editingId()) { this.editingId.set(null); }
      this.load();
    }
    afterNextRender(() => this.focus('psu-form-error'), { injector: this.injector });
  }

  /**
   * A refused draft action (submit / delete): the error interceptor toasts the server's
   * reason (409 / 403); a 404 (the draft is gone) is said here. Both reload the list.
   */
  private actionFailed(err: HttpErrorResponse, fallback: string): void {
    if (err.status === 404) this.toast.error(showErrorHere(err) ?? 'The draft is no longer there.');
    else if (err.status !== 400 && err.status !== 403 && err.status !== 409) this.toast.error(fallback);
    if (err.status === 404 || err.status === 409) this.load();
  }

  // ── Helpers ─────────────────────────────────────────────────────────────
  /** Focuses `id` (else `fallback`) once the reloaded list is drawn. */
  private focusAfterLoad(id: string, fallback?: string): void {
    const ref = effect(() => {
      if (this.loading()) return;
      untracked(() => afterNextRender(() => { if (!this.focus(id) && fallback) this.focus(fallback); },
        { injector: this.injector }));
      ref.destroy();
    }, { injector: this.injector, manualCleanup: true });
  }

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
      else this.focus('psu-heading');
    }, { injector: this.injector });
  }

  initial(name: string | null | undefined): string {
    return (name ?? '?').trim().charAt(0).toUpperCase() || '?';
  }

  hasAny(u: ProjectStatusUpdate): boolean {
    return STATUS_UPDATE_FIELDS.some(f => !!u[f.key]);
  }
}

function stateOf(s: ProjectStatusUpdateState): ProjectStatusUpdateState {
  return {
    projectId: s.projectId, lastStatusUpdateAt: s.lastStatusUpdateAt, daysSinceStatusUpdate: s.daysSinceStatusUpdate,
    isStale: s.isStale, staleAfterDays: s.staleAfterDays, lastRequest: s.lastRequest,
    nextRequestAllowedAt: s.nextRequestAllowedAt, canWrite: s.canWrite, canRequestStatusUpdate: s.canRequestStatusUpdate,
  };
}
