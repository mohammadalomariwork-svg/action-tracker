import {
  ChangeDetectionStrategy, Component, DestroyRef, Injector,
  afterNextRender, computed, effect, inject, input, signal, untracked, viewChild,
} from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { Subject, debounceTime, distinctUntilChanged, switchMap, catchError, of, map } from 'rxjs';

import { ToastService } from '../../../../core/services/toast.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ProjectDependencyService } from '../../../../services/project-dependency.service';
import {
  DEPENDENCY_NOTE_MAX, DependencyCandidate, DependencyCandidateList, DependencyEnd,
  ProjectDependency, ProjectDependencyList,
} from '../../../../models/project-dependency.model';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { MilestoneMarksComponent } from '../milestone-marks/milestone-marks.component';
import { ProjectStatus } from '../../models/project.models';
import { showErrorHere } from '../../../../core/http/server-reason';
import {
  DependencyFormValues, EMPTY_DEPENDENCY_FORM, PROJECT_STATUS_WORDS,
  dependencyProblems, endName, slackLabel, toDependencyInput,
} from '../../../../shared/utils/project-dependency.util';

/** Debounce of the Add form's project search. */
const SEARCH_DEBOUNCE_MS = 300;

/** One group of the block. */
interface DependencyGroup {
  key: 'needs' | 'neededBy' | 'inside';
  title: string;
  help: string;
  rows: ProjectDependency[];
}

/**
 * Dependencies of a project (WO-2026-12 F-4) — below the project page's view, whatever view is
 * open. Display only: a dependency never moves a date.
 *
 * Three groups in words: what this project needs, what needs it, and the links between its own
 * milestones (the Gantt draws those as arrows too). Each row names both ends with the day that
 * counts, the slack in working days (a conflict when the successor starts on or before the day
 * the predecessor finishes) and the note. The server returns a dependency only when the caller
 * sees both ends — a hidden end leaves no trace here.
 *
 * Every control follows a server flag plus the route's policy: Add `canAdd` + `Projects.Edit`
 * (the candidates route has the same policy); Delete `canDelete` + `Projects.Edit`. A manager of
 * a closed project sees `closedReason`. The Add drawer offers the projects the caller sees (the
 * server's candidates, searched by code or name, at most 50) and their milestones (never the
 * General one). Texts are shown as text only.
 *
 * The list is loaded through `ProjectDependencyService.list`, which keeps it in `latest` for
 * the project Gantt's arrows. `reloadToken` reloads it (the page bumps it after saves).
 */
@Component({
  selector: 'app-project-dependencies',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, NgTemplateOutlet, RouterLink, HasPermissionDirective, ConfirmDialogComponent, MilestoneMarksComponent],
  templateUrl: './project-dependencies.component.html',
  styleUrl: './project-dependencies.component.scss',
  host: { '(document:keydown.escape)': 'onEscape($event)' },
})
export class ProjectDependenciesComponent {
  readonly projectId = input.required<string>();
  /** Any change reloads the list (dates of this project or its milestones change the slack). */
  readonly reloadToken = input<unknown>(null);

  private readonly service    = inject(ProjectDependencyService);
  private readonly toast      = inject(ToastService);
  private readonly permState  = inject(PermissionStateService);
  private readonly injector   = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);

  private readonly deleteDialog = viewChild<ConfirmDialogComponent>('deleteDialog');

  readonly noteMax = DEPENDENCY_NOTE_MAX;
  readonly slackLabel = slackLabel;
  readonly endName = endName;

  // ── State ───────────────────────────────────────────────────────────────
  readonly list       = signal<ProjectDependencyList | null>(null);
  readonly loading    = signal(true);
  readonly loadFailed = signal(false);
  readonly busyId     = signal<string | null>(null);

  readonly drawerOpen = signal(false);
  readonly form       = signal<DependencyFormValues>({ ...EMPTY_DEPENDENCY_FORM });
  readonly tried      = signal(false);
  readonly saving     = signal(false);
  readonly formError  = signal<string | null>(null);

  readonly search            = signal('');
  readonly candidates        = signal<DependencyCandidateList | null>(null);
  readonly candidatesLoading = signal(false);
  /** The chosen project, kept while another search runs. */
  readonly chosen            = signal<DependencyCandidate | null>(null);
  private readonly search$   = new Subject<string>();

  readonly pendingDelete = signal<ProjectDependency | null>(null);
  private  returnFocusTo: HTMLElement | null = null;

  private readonly permissions = toSignal(this.permState.permissions$, { initialValue: [] });
  readonly canView = computed(() => { this.permissions(); return this.permState.hasPermission('Projects', 'View'); });

  readonly groups = computed<DependencyGroup[]>(() => {
    const l = this.list();
    if (!l) return [];
    return [
      { key: 'needs', title: 'This project needs', rows: l.needs,
        help: 'Other projects (or their milestones) that must finish before this project (or one of its milestones) starts.' },
      { key: 'neededBy', title: 'Needed by', rows: l.neededBy,
        help: 'Other projects (or their milestones) that wait for this project (or one of its milestones) to finish.' },
      { key: 'inside', title: 'Inside this project', rows: l.inside,
        help: 'Milestones of this project that wait for another of its milestones. The Gantt draws them as arrows.' },
    ];
  });
  readonly total = computed(() => this.groups().reduce((n, g) => n + g.rows.length, 0));
  readonly conflicts = computed(() => this.groups().reduce((n, g) => n + g.rows.filter(r => r.isConflict).length, 0));

  /** This project in the candidates (always the first entry). */
  readonly self = computed(() => this.candidates()?.items.find(c => c.isThisProject) ?? null);
  /** The projects the predecessor list offers: the chosen one stays even when the search no longer finds it. */
  readonly projectOptions = computed<DependencyCandidate[]>(() => {
    const others = (this.candidates()?.items ?? []).filter(c => !c.isThisProject);
    const c = this.chosen();
    return c && !c.isThisProject && !others.some(o => o.projectId === c.projectId) ? [c, ...others] : others;
  });
  /** This project's milestones (the successor side; General never offered). */
  readonly ownMilestones = computed(() => this.self()?.milestones ?? []);
  /** The chosen project's milestones; inside this project, not the successor's own milestone. */
  readonly predecessorMilestones = computed(() => {
    const c = this.chosen();
    if (!c) return [];
    const succ = this.form().successorMilestoneId;
    return c.isThisProject ? c.milestones.filter(m => m.id !== succ) : c.milestones;
  });
  /** Linking two of this project's milestones needs at least two of them. */
  readonly canLinkInside = computed(() => this.ownMilestones().length >= 2);

  readonly problems = computed(() => dependencyProblems(this.form(), this.projectId()));
  readonly shownProblems = computed(() => this.tried() ? this.problems() : []);

  constructor() {
    effect(() => {
      this.projectId();
      this.reloadToken();
      if (!this.canView()) { this.loading.set(false); return; }
      untracked(() => this.load());
    });

    this.search$.pipe(
      debounceTime(SEARCH_DEBOUNCE_MS),
      distinctUntilChanged(),
      switchMap(term => {
        this.candidatesLoading.set(true);
        return this.service.candidates(this.projectId(), term).pipe(
          map(r => ({ ok: true as const, data: r.data ?? null })),
          catchError((err: HttpErrorResponse) => of({ ok: false as const, err })),
        );
      }),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe(result => {
      this.candidatesLoading.set(false);
      if (result.ok) {
        this.candidates.set(result.data);
      } else if (this.drawerOpen()) {
        this.formError.set(showErrorHere(result.err) ?? 'The projects could not be loaded.');
      }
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

  // ── Add drawer ──────────────────────────────────────────────────────────
  openAdd(trigger: HTMLElement): void {
    this.returnFocusTo = trigger;
    this.form.set({ ...EMPTY_DEPENDENCY_FORM });
    this.chosen.set(null);
    this.tried.set(false);
    this.formError.set(null);
    this.saving.set(false);
    this.search.set('');
    this.candidates.set(null);
    this.drawerOpen.set(true);
    this.loadCandidatesNow('');
    afterNextRender(() => this.focus('pdep-f-search'), { injector: this.injector });
  }

  /** The first list at once (the debounced stream serves typing). */
  private loadCandidatesNow(term: string): void {
    this.candidatesLoading.set(true);
    this.service.candidates(this.projectId(), term)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: r => { this.candidatesLoading.set(false); this.candidates.set(r.data ?? null); },
        error: (err: HttpErrorResponse) => {
          this.candidatesLoading.set(false);
          this.candidates.set({ items: [], hasMore: false });
          this.formError.set(showErrorHere(err) ?? 'The projects could not be loaded.');
        },
      });
  }

  onSearch(event: Event): void {
    const term = (event.target as HTMLInputElement).value;
    this.search.set(term);
    this.search$.next(term.trim());
  }

  closeDrawer(): void {
    if (this.saving()) return;
    this.drawerOpen.set(false);
    this.restoreFocus();
  }

  choosePredecessorProject(event: Event): void {
    const id = (event.target as HTMLSelectElement).value;
    const all = [...this.projectOptions(), ...(this.self() ? [this.self()!] : [])];
    this.chosen.set(all.find(c => c.projectId === id) ?? null);
    this.form.set({ ...this.form(), predecessorProjectId: id, predecessorMilestoneId: '' });
    this.formError.set(null);
  }

  setField(key: 'predecessorMilestoneId' | 'successorMilestoneId' | 'note', event: Event): void {
    const value = (event.target as HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement).value;
    const next = { ...this.form(), [key]: value };
    // Inside this project a milestone cannot need itself: clear a clash with the new choice.
    if (key === 'successorMilestoneId' && this.chosen()?.isThisProject && next.predecessorMilestoneId === value) {
      next.predecessorMilestoneId = '';
    }
    this.form.set(next);
    this.formError.set(null);
  }

  noteLength(): number {
    return this.form().note.trim().length;
  }

  save(): void {
    if (!this.drawerOpen() || this.saving()) return;
    this.tried.set(true);
    if (this.problems().length > 0) {
      afterNextRender(() => this.focus('pdep-problems'), { injector: this.injector });
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    this.service.create(this.projectId(), toDependencyInput(this.form())).subscribe({
      next: r => {
        this.saving.set(false);
        this.drawerOpen.set(false);
        this.returnFocusTo = null;
        this.toast.success('Dependency added.');
        this.load();
        this.focusAfterLoad(`pdep-${r?.data?.id ?? ''}`, 'pdep-heading');
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        this.formError.set(showErrorHere(err) ?? 'The dependency could not be added.');
        if (err.status === 404 || err.status === 409) this.load();
        afterNextRender(() => this.focus('pdep-form-error'), { injector: this.injector });
      },
    });
  }

  /** Esc closes the drawer (the dialog handles its own). */
  onEscape(event: Event): void {
    if (!this.drawerOpen() || this.saving() || document.querySelector('.modal.show')) return;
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

  // ── Delete ──────────────────────────────────────────────────────────────
  askDelete(d: ProjectDependency, trigger: HTMLElement): void {
    this.pendingDelete.set(d);
    this.returnFocusTo = trigger;
    this.deleteDialog()?.open();
  }

  readonly deleteMessage = computed(() => {
    const d = this.pendingDelete();
    return d
      ? `Remove the dependency "${this.describe(d.successor)} needs ${this.describe(d.predecessor)}"? ` +
        'No date changes; it can be added again.'
      : '';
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
        this.toast.success('Dependency removed.');
        this.load();
        this.focusAfterLoad('pdep-add-btn', 'pdep-heading');
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        // 403 / 409: the interceptor toasts the server's reason; a 404 (already gone) is said here.
        if (err.status === 404) this.toast.error(showErrorHere(err) ?? 'The dependency is no longer there.');
        else if (err.status !== 400 && err.status !== 403 && err.status !== 409) this.toast.error('The dependency could not be removed.');
        if (err.status === 404 || err.status === 409) this.load();
        this.restoreFocus();
      },
    });
  }

  // ── Helpers ─────────────────────────────────────────────────────────────
  isHere(end: DependencyEnd): boolean {
    return end.projectId === this.projectId();
  }

  /** The other project's status in words, when it is not simply active. */
  otherStatus(end: DependencyEnd): string | null {
    return end.projectStatus === ProjectStatus.Active ? null : PROJECT_STATUS_WORDS[end.projectStatus] ?? end.projectStatus;
  }

  /** "this project", "milestone MS-003 Build" or "PRJ-2026-047 Vendor framework · MS-010 Signed" — for the confirm text. */
  describe(end: DependencyEnd): string {
    if (this.isHere(end)) return end.milestoneId ? `milestone ${endName(end)}` : 'this project';
    const project = `${end.projectCode} ${end.projectName}`;
    return end.milestoneId ? `${project} · ${endName(end)}` : project;
  }

  candidateLabel(c: DependencyCandidate): string {
    const status = c.status === ProjectStatus.Active ? '' : ` (${PROJECT_STATUS_WORDS[c.status] ?? c.status})`;
    return `${c.projectCode} · ${c.projectName}${status}`;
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
      else this.focus('pdep-heading');
    }, { injector: this.injector });
  }
}
