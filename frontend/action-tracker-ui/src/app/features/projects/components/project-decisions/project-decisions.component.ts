import {
  ChangeDetectionStrategy, Component, DestroyRef, Injector,
  afterNextRender, computed, effect, inject, input, output, signal, untracked, viewChild,
} from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';

import { ToastService } from '../../../../core/services/toast.service';
import { DocumentService } from '../../../../core/services/document.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ProjectDecisionService } from '../../../../services/project-decision.service';
import { MilestoneService } from '../../services/milestone.service';
import { MilestoneResponse } from '../../models/milestone.models';
import {
  DECISION_IMPACT_MAX, DECISION_TEXT_MAX, DECISION_TITLE_MAX,
  DecisionOwnerOption, ProjectDecision, ProjectDecisionList, ProjectDecisionStats, ProjectDecisionStatus,
} from '../../../../models/project-decision.model';
import type { WorkspaceCalendarRules } from '../../../../services/workspace-calendar.service';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { DecideDialogComponent } from '../../../../shared/components/decide-dialog/decide-dialog.component';
import { DocumentsSectionComponent } from '../../../../shared/components/documents-section/documents-section.component';
import { StagedFilesComponent } from '../../../../shared/components/staged-files/staged-files.component';
import { MAX_FILES_PER_RECORD, fileBaseName } from '../../../../shared/utils/staged-files.util';
import { WorkingDayHintComponent } from '../../../../shared/components/working-day-hint/working-day-hint.component';
import { showErrorHere } from '../../../../core/http/server-reason';
import { nonWorkingDatesMessage, toIsoDateOrNull } from '../../../../shared/validators/working-day.validator';
import {
  DECISION_STATUS_LABELS, DecisionFormValues, EMPTY_DECISION_FORM,
  daysPendingLabel, decisionProblems, toDecisionInput,
} from '../../../../shared/utils/project-decision-rules.util';

export type DecisionFilter = 'all' | ProjectDecisionStatus;

/** An owner choice; `current` = the stored owner, who no longer sees the project. */
export type OwnerChoice = DecisionOwnerOption & { current?: boolean };

/** The server's field label for the working-day rule (`ProjectDecisionService.NeededByField`). */
const NEEDED_BY_FIELD = 'Needed by';

/**
 * Project decisions (WO-2026-12 F-3) — the project page's "Decisions" view.
 *
 * Counts on top (from the page's one stats call — `stats`), a filter (All / Pending / Decided /
 * Withdrawn), the decisions as cards: pending first by needed-by date, then the rest newest
 * first (the server's order). A form drawer raises and edits; the shared Decide dialog records
 * a decision; Withdraw and Delete ask first. A manager can show the deleted ones and restore them.
 *
 * Every control follows a server flag plus the route's policy: Raise `canRaise` +
 * `Projects.Edit`; Edit / Delete `canManage` + `Projects.Edit`; Withdraw `canWithdraw` +
 * `Projects.Edit`; Decide `canDecide` + `Projects.View`; Restore `canRestore` + `Projects.Edit`.
 * The owner list is the server's (`owner-candidates`: only people who already see the project);
 * the milestone list needs `Milestones.View`. The needed-by date follows the working-day rule
 * when set or changed. Texts are shown as text only. `changed` asks the page for new stats.
 *
 * Files (2026-12-08 — they replace the project's own files): the raise drawer stages up to 10
 * files ("Attach files") and uploads them once the decision is raised; each live decision has
 * a "Files (n)" panel. Adding and removing follow the decision's own `canManage` + `Projects.Edit`
 * (the managers, while it is pending and the project open); otherwise the files are read-only.
 */
@Component({
  selector: 'app-project-decisions',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe, NgTemplateOutlet, HasPermissionDirective, ConfirmDialogComponent, DecideDialogComponent, WorkingDayHintComponent,
    DocumentsSectionComponent, StagedFilesComponent,
  ],
  templateUrl: './project-decisions.component.html',
  styleUrl: './project-decisions.component.scss',
  host: { '(document:keydown.escape)': 'onEscape($event)' },
})
export class ProjectDecisionsComponent {
  readonly projectId = input.required<string>();
  /** The project's workspace calendar (`injectWorkspaceCalendar`) for the needed-by date. */
  readonly calendar  = input<WorkspaceCalendarRules | null>(null);
  /** The project's decision counts — the page loads them once per load and after `changed`. */
  readonly stats     = input<ProjectDecisionStats | null>(null);

  /** Something changed (raise, edit, withdraw, decide, delete, restore): the counts are out of date. */
  readonly changed = output<void>();

  private readonly service    = inject(ProjectDecisionService);
  private readonly docSvc     = inject(DocumentService);
  private readonly milestoneService = inject(MilestoneService);
  private readonly toast      = inject(ToastService);
  private readonly permState  = inject(PermissionStateService);
  private readonly injector   = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);

  private readonly withdrawDialog = viewChild<ConfirmDialogComponent>('withdrawDialog');
  private readonly deleteDialog   = viewChild<ConfirmDialogComponent>('deleteDialog');
  private readonly decideDialog   = viewChild<DecideDialogComponent>('decideDialog');

  readonly labels = DECISION_STATUS_LABELS;
  readonly titleMax = DECISION_TITLE_MAX;
  readonly textMax = DECISION_TEXT_MAX;
  readonly impactMax = DECISION_IMPACT_MAX;
  readonly filters: readonly DecisionFilter[] = ['all', 'pending', 'decided', 'withdrawn'];
  readonly maxFiles = MAX_FILES_PER_RECORD;

  // ── State ───────────────────────────────────────────────────────────────
  readonly list        = signal<ProjectDecisionList | null>(null);
  readonly loading     = signal(true);
  readonly loadFailed  = signal(false);
  readonly filter      = signal<DecisionFilter>('all');
  readonly busyId      = signal<string | null>(null);

  readonly showDeleted    = signal(false);
  readonly deletedList    = signal<ProjectDecision[] | null>(null);
  readonly deletedLoading = signal(false);
  readonly deletedFailed  = signal(false);

  /** The form drawer: null = closed, 'new' = raise, else the decision being edited. */
  readonly drawer       = signal<'new' | ProjectDecision | null>(null);
  readonly form         = signal<DecisionFormValues>({ ...EMPTY_DECISION_FORM });
  readonly tried        = signal(false);
  readonly saving       = signal(false);
  readonly formError    = signal<string | null>(null);
  readonly owners       = signal<DecisionOwnerOption[] | null>(null);
  readonly ownersFailed = signal(false);
  readonly milestones   = signal<MilestoneResponse[] | null>(null);
  /** Files picked in the raise drawer, uploaded once the decision is raised. */
  readonly staged       = signal<File[]>([]);

  /** Decisions whose files panel is open, and counts reported by open panels. */
  readonly openFiles  = signal<ReadonlySet<string>>(new Set());
  readonly fileCounts = signal<ReadonlyMap<string, number>>(new Map());

  readonly pendingWithdraw = signal<ProjectDecision | null>(null);
  readonly pendingDelete   = signal<ProjectDecision | null>(null);
  private  returnFocusTo: HTMLElement | null = null;

  private readonly permissions = toSignal(this.permState.permissions$, { initialValue: [] });
  readonly canView = computed(() => { this.permissions(); return this.permState.hasPermission('Projects', 'View'); });
  private readonly canViewMilestones = computed(() => { this.permissions(); return this.permState.hasPermission('Milestones', 'View'); });
  readonly canEditPerm = computed(() => { this.permissions(); return this.permState.hasPermission('Projects', 'Edit'); });

  readonly items = computed(() => this.list()?.items ?? []);
  /** Manages the project: may raise now, or would if it were open. */
  readonly isManager = computed(() => !!this.list()?.canRaise || !!this.list()?.closedReason);
  readonly counts = computed<Record<DecisionFilter, number>>(() => {
    const s = this.stats();
    if (s) return { all: s.total, pending: s.pending, decided: s.decided, withdrawn: s.withdrawn };
    const items = this.items();
    return {
      all: items.length,
      pending: items.filter(d => d.status === 'pending').length,
      decided: items.filter(d => d.status === 'decided').length,
      withdrawn: items.filter(d => d.status === 'withdrawn').length,
    };
  });
  readonly oldPending = computed(() => this.stats()?.oldPending ?? this.items().filter(d => d.isOld).length);
  readonly overduePending = computed(() => this.stats()?.overduePending ?? this.items().filter(d => d.isOverdue).length);
  readonly oldAfterDays = computed(() => this.stats()?.oldAfterDays ?? this.list()?.oldAfterDays ?? 10);
  readonly shown = computed(() => {
    const f = this.filter();
    return f === 'all' ? this.items() : this.items().filter(d => d.status === f);
  });

  readonly editing = computed(() => { const d = this.drawer(); return d && d !== 'new' ? d : null; });
  readonly originalNeededBy = computed(() => toIsoDateOrNull(this.editing()?.neededByDate ?? null));
  /** The owner list for the form; an edit keeps a current owner who no longer sees the project (the server keeps an unchanged owner). */
  readonly ownerOptions = computed<OwnerChoice[]>(() => {
    const list = this.owners() ?? [];
    const e = this.editing();
    if (e && !list.some(o => o.userId === e.decisionOwnerUserId)) {
      return [...list, { userId: e.decisionOwnerUserId, fullName: e.decisionOwnerName, links: [], current: true }];
    }
    return list;
  });
  readonly milestoneOptions = computed(() => {
    const list = (this.milestones() ?? []).map(m => ({ id: m.id, label: `${m.milestoneCode} · ${m.name}` }));
    const e = this.editing();
    if (e?.milestoneId && !list.some(m => m.id === e.milestoneId)) {
      list.push({ id: e.milestoneId, label: e.milestoneCode ? `${e.milestoneCode} · ${e.milestoneName ?? ''}` : 'Deleted milestone (kept until changed)' });
    }
    return list;
  });
  readonly problems = computed(() => {
    const list = decisionProblems(this.form());
    const day = nonWorkingDatesMessage(this.calendar(), [
      { field: NEEDED_BY_FIELD, value: this.form().neededByDate, original: this.originalNeededBy() },
    ]);
    return day ? [...list, day] : list;
  });
  readonly shownProblems = computed(() => this.tried() ? this.problems() : []);

  constructor() {
    effect(() => {
      this.projectId();
      if (!this.canView()) { this.loading.set(false); return; }
      untracked(() => { this.load(); this.showDeleted.set(false); this.deletedList.set(null); this.milestones.set(null); });
    });
  }

  // ── Loading ─────────────────────────────────────────────────────────────
  load(): void {
    this.loading.set(true);
    this.loadFailed.set(false);
    this.service.list(this.projectId())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: r => { this.list.set(r.data ?? null); this.loading.set(false); },
        error: () => { this.loading.set(false); this.loadFailed.set(true); },
      });
  }

  private loadDeleted(): void {
    this.deletedLoading.set(true);
    this.deletedFailed.set(false);
    this.service.list(this.projectId(), true)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: r => { this.deletedList.set(r.data?.items ?? []); this.deletedLoading.set(false); },
        error: (err: HttpErrorResponse) => {
          this.deletedLoading.set(false);
          this.deletedFailed.set(true);
          showErrorHere(err);
        },
      });
  }

  /** After a change: the list (and the deleted list when shown) again, and new counts for the page. */
  private reloadAll(): void {
    this.load();
    if (this.showDeleted()) this.loadDeleted();
    this.changed.emit();
  }

  setFilter(f: DecisionFilter): void {
    this.filter.set(f);
  }

  toggleDeleted(event: Event): void {
    const on = (event.target as HTMLInputElement).checked;
    this.showDeleted.set(on);
    if (on) this.loadDeleted(); else this.deletedList.set(null);
  }

  // ── Form drawer ─────────────────────────────────────────────────────────
  openRaise(trigger: HTMLElement): void {
    this.openDrawer('new', { ...EMPTY_DECISION_FORM }, trigger);
  }

  openEdit(d: ProjectDecision, trigger: HTMLElement): void {
    this.openDrawer(d, {
      title: d.title,
      description: d.description ?? '',
      impactIfLate: d.impactIfLate ?? '',
      neededByDate: toIsoDateOrNull(d.neededByDate ?? null) ?? '',
      milestoneId: d.milestoneId ?? '',
      decisionOwnerUserId: d.decisionOwnerUserId,
    }, trigger);
  }

  private openDrawer(mode: 'new' | ProjectDecision, values: DecisionFormValues, trigger: HTMLElement): void {
    this.returnFocusTo = trigger;
    this.form.set(values);
    this.tried.set(false);
    this.formError.set(null);
    this.saving.set(false);
    this.staged.set([]);
    this.drawer.set(mode);
    this.loadOwners();
    this.loadMilestones();
    afterNextRender(() => this.focus('dec-f-title'), { injector: this.injector });
  }

  private loadOwners(): void {
    this.owners.set(null);
    this.ownersFailed.set(false);
    this.service.ownerCandidates(this.projectId())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: r => this.owners.set(r.data ?? []),
        error: (err: HttpErrorResponse) => {
          this.owners.set([]);
          this.ownersFailed.set(true);
          this.formError.set(showErrorHere(err) ?? 'The list of people could not be loaded.');
        },
      });
  }

  /** Once per project, and only with Milestones.View (the milestone route's policy). */
  private loadMilestones(): void {
    if (this.milestones() !== null || !this.canViewMilestones()) return;
    this.milestones.set([]);
    this.milestoneService.getByProject(this.projectId())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: r => this.milestones.set((r.data ?? []).slice().sort((a, b) => a.sequenceOrder - b.sequenceOrder)),
        error: (err: HttpErrorResponse) => { showErrorHere(err); this.milestones.set(null); },
      });
  }

  closeDrawer(): void {
    if (this.saving()) return;
    this.drawer.set(null);
    this.restoreFocus();
  }

  setField(key: keyof DecisionFormValues, event: Event): void {
    this.setValue(key, (event.target as HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement).value);
  }

  setValue(key: keyof DecisionFormValues, value: string): void {
    this.form.set({ ...this.form(), [key]: value });
    this.formError.set(null);
  }

  length(key: 'title' | 'description' | 'impactIfLate'): number {
    return (this.form()[key] ?? '').trim().length;
  }

  save(): void {
    const mode = this.drawer();
    if (!mode || this.saving()) return;
    this.tried.set(true);
    if (this.problems().length > 0) {
      afterNextRender(() => this.focus('dec-problems'), { injector: this.injector });
      return;
    }
    if (mode === 'new' && this.staged().length > 0) { void this.raiseWithFiles(); return; }
    this.saving.set(true);
    this.formError.set(null);
    const body = toDecisionInput(this.form());
    const request = mode === 'new'
      ? this.service.create(this.projectId(), body)
      : this.service.update(this.projectId(), mode.id, body);
    request.subscribe({
      next: r => {
        this.saving.set(false);
        this.drawer.set(null);
        this.returnFocusTo = null;
        const code = r?.data?.decisionCode ?? (mode === 'new' ? 'The decision' : mode.decisionCode);
        this.toast.success(mode === 'new' ? `${code} raised. The decision owner has been told.` : `${code} saved.`);
        if (this.filter() !== 'all' && this.filter() !== 'pending') this.filter.set('all');
        this.reloadAll();
        this.focusAfterLoad(`dec-${r?.data?.id ?? (mode === 'new' ? '' : mode.id)}`, 'dec-heading');
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        this.formError.set(showErrorHere(err) ?? 'The decision could not be saved.');
        if (err.status === 404 || err.status === 409) this.reloadAll();
        afterNextRender(() => this.focus('dec-form-error'), { injector: this.injector });
      },
    });
  }

  /**
   * Raise with staged files: the decision first, then each file. A refused raise stays in
   * the drawer; an upload failure leaves the decision raised with the files that arrived and
   * says which file was not attached.
   */
  private async raiseWithFiles(): Promise<void> {
    const files = [...this.staged()];
    this.saving.set(true);
    this.formError.set(null);
    let created: ProjectDecision | null = null;
    let failedFile: string | null = null;
    try {
      created = (await firstValueFrom(this.service.create(this.projectId(), toDecisionInput(this.form())))).data;
      for (const file of files) {
        failedFile = file.name;
        await firstValueFrom(this.docSvc.upload('ProjectDecision', created.id, fileBaseName(file.name), file));
      }
      this.saving.set(false);
      this.drawer.set(null);
      this.returnFocusTo = null;
      this.toast.success(`${created.decisionCode} raised with its files. The decision owner has been told.`);
      this.afterRaised(created.id);
    } catch (err) {
      this.saving.set(false);
      if (!created) {
        this.formError.set(showErrorHere(err) ?? 'The decision could not be saved.');
        const status = (err as HttpErrorResponse)?.status;
        if (status === 404 || status === 409) this.reloadAll();
        afterNextRender(() => this.focus('dec-form-error'), { injector: this.injector });
        return;
      }
      // The decision exists: close the drawer and say which file did not arrive.
      this.drawer.set(null);
      this.returnFocusTo = null;
      // This toast carries the server's reason, so the error interceptor stays silent.
      const reason = showErrorHere(err);
      this.toast.error(`${created.decisionCode} was raised, but “${failedFile}” could not be attached` +
        (reason ? ': ' + reason : '.') + ' Add it from the decision’s files.');
      this.afterRaised(created.id);
    }
  }

  private afterRaised(id: string): void {
    if (this.filter() !== 'all' && this.filter() !== 'pending') this.filter.set('all');
    this.reloadAll();
    this.focusAfterLoad(`dec-${id}`, 'dec-heading');
  }

  // ── Files of a decision ─────────────────────────────────────────────────
  /** May add and remove the decision's files: the same right as editing it. */
  canAttach(d: ProjectDecision): boolean {
    return d.canManage && this.canEditPerm();
  }

  fileCount(d: ProjectDecision): number {
    return this.fileCounts().get(d.id) ?? d.documentCount ?? 0;
  }

  filesOpen(decisionId: string): boolean {
    return this.openFiles().has(decisionId);
  }

  toggleFiles(decisionId: string): void {
    const next = new Set(this.openFiles());
    if (next.has(decisionId)) next.delete(decisionId); else next.add(decisionId);
    this.openFiles.set(next);
  }

  setFileCount(decisionId: string, count: number): void {
    if (this.fileCounts().get(decisionId) === count) return;
    const next = new Map(this.fileCounts());
    next.set(decisionId, count);
    this.fileCounts.set(next);
  }

  /** Esc closes the drawer (the dialogs handle their own). */
  onEscape(event: Event): void {
    if (!this.drawer() || this.saving() || document.querySelector('.modal.show')) return;
    event.preventDefault();
    this.closeDrawer();
  }

  /** Keeps Tab inside the open drawer. */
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

  // ── Decide ──────────────────────────────────────────────────────────────
  openDecide(d: ProjectDecision, trigger: HTMLElement): void {
    this.decideDialog()?.open(d, trigger);
  }

  onDecided(d: ProjectDecision): void {
    this.reloadAll();
    this.focusAfterLoad(`dec-${d.id}`, 'dec-heading');
  }

  onDecideRefused(): void {
    this.reloadAll();
  }

  // ── Withdraw / delete / restore ─────────────────────────────────────────
  askWithdraw(d: ProjectDecision, trigger: HTMLElement): void {
    this.pendingWithdraw.set(d);
    this.returnFocusTo = trigger;
    this.withdrawDialog()?.open();
  }

  readonly withdrawMessage = computed(() => {
    const d = this.pendingWithdraw();
    return d
      ? `Withdraw ${d.decisionCode} "${d.title}"? No decision will be needed any more; the decision owner, ` +
        `${d.decisionOwnerName}, is told in the app (unless that is you). ` +
        'A withdrawn decision cannot be changed or reopened.'
      : '';
  });

  onWithdrawConfirmed(confirmed: boolean): void {
    const d = this.pendingWithdraw();
    this.pendingWithdraw.set(null);
    if (!confirmed || !d) { this.restoreFocus(); return; }
    this.busyId.set(d.id);
    this.service.withdraw(this.projectId(), d.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.returnFocusTo = null;
        this.toast.success(`${d.decisionCode} withdrawn.`);
        this.reloadAll();
        this.focusAfterLoad(`dec-${d.id}`, 'dec-heading');
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        this.actionFailed(err, 'The decision could not be withdrawn.');
        this.restoreFocus();
      },
    });
  }

  askDelete(d: ProjectDecision, trigger: HTMLElement): void {
    this.pendingDelete.set(d);
    this.returnFocusTo = trigger;
    this.deleteDialog()?.open();
  }

  readonly deleteMessage = computed(() => {
    const d = this.pendingDelete();
    return d ? `Delete ${d.decisionCode} "${d.title}"? It can be restored from the deleted decisions.` : '';
  });

  onDeleteConfirmed(confirmed: boolean): void {
    const d = this.pendingDelete();
    this.pendingDelete.set(null);
    if (!confirmed || !d) { this.restoreFocus(); return; }
    this.busyId.set(d.id);
    this.service.delete(this.projectId(), d.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.returnFocusTo = null;
        this.toast.success(`${d.decisionCode} deleted.`);
        this.reloadAll();
        this.focusAfterLoad('dec-raise-btn', 'dec-heading');
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        this.actionFailed(err, 'The decision could not be deleted.');
        this.restoreFocus();
      },
    });
  }

  restore(d: ProjectDecision): void {
    if (this.busyId()) return;
    this.busyId.set(d.id);
    this.service.restore(this.projectId(), d.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.toast.success(`${d.decisionCode} restored.`);
        this.reloadAll();
        this.focusAfterLoad(`dec-${d.id}`, 'dec-heading');
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        this.actionFailed(err, 'The decision could not be restored.');
        if (this.showDeleted()) this.loadDeleted();
      },
    });
  }

  // ── Errors ──────────────────────────────────────────────────────────────
  /**
   * A refused action: the error interceptor toasts the server's reason (403 / 409); a 404 (the
   * decision is gone) is said here. 404 / 409 reload the list.
   */
  private actionFailed(err: HttpErrorResponse, fallback: string): void {
    if (err.status === 404) this.toast.error(showErrorHere(err) ?? 'The decision is no longer there.');
    else if (err.status !== 400 && err.status !== 403 && err.status !== 409) this.toast.error(fallback);
    if (err.status === 404 || err.status === 409) this.reloadAll();
  }

  // ── Helpers ─────────────────────────────────────────────────────────────
  daysPending(d: ProjectDecision): string | null {
    return daysPendingLabel(d.daysPending);
  }

  statusLabel(d: ProjectDecision): string {
    return this.labels[d.status] ?? d.status;
  }

  filterLabel(f: DecisionFilter): string {
    return f === 'all' ? 'All' : this.labels[f];
  }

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
      else this.focus('dec-heading');
    }, { injector: this.injector });
  }
}
