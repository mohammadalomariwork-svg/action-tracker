import { DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, HostListener, Injector, OnInit, afterNextRender, computed,
  effect, inject, input, output, signal, untracked,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { Subject, Subscription, debounceTime, distinctUntilChanged, forkJoin } from 'rxjs';

import { showErrorHere } from '../../../../core/http/server-reason';
import { ActionPriority, ActionSource } from '../../../../core/models/action-item.model';
import { AuthService } from '../../../../core/services/auth.service';
import { ToastService } from '../../../../core/services/toast.service';
import {
  CommitteeInboxConvertResult, CommitteeInboxItem, ProjectTarget, ProjectTargetMilestones, WorkspaceTarget,
} from '../../../../models/committee-inbox.model';
import { PersonOption } from '../../../../models/project-people.model';
import { CommitteeInboxService } from '../../../../services/committee-inbox.service';
import { injectWorkspaceCalendar } from '../../../../services/workspace-calendar.service';
import { ActionSourceFieldsComponent } from '../../../../shared/components/action-source-fields/action-source-fields.component';
import { PersonPickerComponent } from '../../../../shared/components/person-picker/person-picker.component';
import { TagInputComponent } from '../../../../shared/components/tag-input/tag-input.component';
import { WorkingDayHintComponent } from '../../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../../shared/components/working-days/working-days.component';
import { toActionPriority } from '../../../../shared/utils/action-enum.util';
import { todayInTimeZone } from '../../../../shared/utils/actual-dates.util';
import {
  actionLabel, committeeConvertBody, committeeSourceDate, meetingLabel,
} from '../../../../shared/utils/committee-inbox.util';
import { userListOptions } from '../../../../shared/utils/project-people.util';
import { tagsProblem } from '../../../../shared/utils/tag-rules.util';
import { nonWorkingDatesMessage, workingDayValidator } from '../../../../shared/validators/working-day.validator';

const PRIORITIES: { value: ActionPriority; label: string }[] = [
  { value: ActionPriority.Critical, label: 'Critical' },
  { value: ActionPriority.High, label: 'High' },
  { value: ActionPriority.Medium, label: 'Medium' },
  { value: ActionPriority.Low, label: 'Low' },
];

/** The server's limits of the create body (`CommitteeInboxConvertDto`); the inputs cannot go past them. */
const TITLE_MAX = 255;
const DESCRIPTION_MAX = 5000;

type LoadState = 'loading' | 'ready' | 'failed';

/** Why the drawer closed without creating: the row is no longer open (the server's reason), or the user left. */
export interface CommitteeRowGone {
  inboxId: number;
  message: string;
  totalCount: number;
}

/**
 * WO-2026-15 CM-2 — **Create action** from a committee action: the action drawer pattern of My Actions, filled from
 * the row (title, description, planned end, priority when theirs is one of ours).
 *
 *  - **Where** comes only from the inbox's own target routes (`/api/committee-inbox/targets/…`): a workspace for a
 *    standalone item, or a project and one of its milestones. A place outside them cannot be chosen, and Save needs one.
 *  - **Assignees**: the signed-in person, fixed (Q3 — the server always adds them), plus others from the place's pool.
 *  - The web forms' parts do the field work, unchanged: `app-working-day-hint` / `app-working-days` with the place's
 *    calendar (through the project for a project reached only by a role), `app-tag-input`, `app-person-picker`, and
 *    `app-action-source-fields` read-only for the source the server sets (Meeting, the row's reference and date).
 *  - The server decides. A 404 / 409 means either that the row is no longer open or a refusal of the create (a place
 *    that is not a target, a closed project): the inbox is read again — a row that is gone leaves the list (`gone`),
 *    otherwise the reason is shown here and the row stays.
 */
@Component({
  selector: 'app-committee-convert-drawer',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, DatePipe, PersonPickerComponent, TagInputComponent, WorkingDayHintComponent, WorkingDaysComponent,
    ActionSourceFieldsComponent,
  ],
  templateUrl: './committee-convert-drawer.component.html',
  styleUrl: './committee-convert-drawer.component.scss',
})
export class CommitteeConvertDrawerComponent implements OnInit {
  /** The committee action being converted. */
  readonly item = input.required<CommitteeInboxItem>();
  readonly closed = output<void>();
  readonly converted = output<CommitteeInboxConvertResult>();
  /** The row was converted or dismissed meanwhile (or is not the caller's): it leaves the list. */
  readonly gone = output<CommitteeRowGone>();

  private readonly inbox = inject(CommitteeInboxService);
  private readonly toast = inject(ToastService);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly currentUser = toSignal(inject(AuthService).currentUser$, { initialValue: null });

  protected readonly priorities = PRIORITIES;
  protected readonly titleMax = TITLE_MAX;
  protected readonly descriptionMax = DESCRIPTION_MAX;
  protected readonly ActionSource = ActionSource;
  protected readonly meetingLabel = meetingLabel;
  protected readonly actionLabel = actionLabel;

  /** Drives the slide-in (the drawer is created closed, then opened on the next frame). */
  protected readonly opened = signal(false);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    workspaceId: [''],
    milestoneId: [''],
    title: ['', [Validators.required, Validators.maxLength(TITLE_MAX)]],
    description: ['', Validators.maxLength(DESCRIPTION_MAX)],
    priority: [ActionPriority.Medium as ActionPriority, Validators.required],
    startDate: [''],
    dueDate: ['', Validators.required],
  });
  private readonly formValue = signal(this.form.getRawValue());

  // ── Where ─────────────────────────────────────────────────────────────────────────────────────────────────────────
  protected readonly kind = signal<'workspace' | 'project'>('workspace');
  protected readonly placesState = signal<LoadState>('loading');
  protected readonly placesError = signal<string | null>(null);
  protected readonly workspaces = signal<WorkspaceTarget[]>([]);
  /** Whether the caller has any project target (from the first, unsearched page). */
  protected readonly hasProjects = signal(false);

  protected readonly project = signal<ProjectTarget | null>(null);
  protected readonly search = signal('');
  protected readonly results = signal<ProjectTarget[]>([]);
  protected readonly resultsTotal = signal(0);
  protected readonly resultsState = signal<LoadState>('ready');
  protected readonly resultsError = signal<string | null>(null);
  private resultsPage = 1;
  private readonly searches = new Subject<string>();
  private resultsSub: Subscription | null = null;

  protected readonly milestones = signal<ProjectTargetMilestones | null>(null);
  protected readonly milestonesError = signal<string | null>(null);
  private readonly milestoneId = signal('');

  /** The chosen workspace (standalone) or the project's. */
  protected readonly workspaceId = signal<string | null>(null);
  /** A project reached only through a project role: its calendar through the project, no workspace route. */
  private readonly viaProject = computed(() => {
    const p = this.project();
    return this.kind() === 'project' && p && !p.canOpenWorkspace ? p.projectId : null;
  });
  protected readonly calendar = injectWorkspaceCalendar(() => this.workspaceId(), () => this.viaProject());
  /** Tag suggestions come from the workspace — not for a project reached only through a project role (D5). */
  protected readonly tagWorkspace = computed(() => {
    if (this.kind() === 'workspace') return this.workspaceId();
    const p = this.project();
    return p?.canOpenWorkspace ? p.workspaceId : null;
  });

  // ── People and tags ───────────────────────────────────────────────────────────────────────────────────────────────
  protected readonly pool = signal<PersonOption[] | null>(null);
  protected readonly poolState = signal<LoadState | 'idle'>('idle');
  protected readonly poolNote = signal<string | null>(null);
  protected readonly others = signal<PersonOption[]>([]);
  protected readonly tags = signal<string[]>([]);
  private poolSub: Subscription | null = null;

  protected readonly myId = computed(() => this.currentUser()?.userId ?? '');
  protected readonly excludeMe = computed(() => (this.myId() ? [this.myId()] : []));
  /** The fixed chip: the pool's name for the caller, else the signed-in name. */
  protected readonly myName = computed(() => {
    const id = this.myId().toLowerCase();
    return this.pool()?.find(p => p.userId.toLowerCase() === id)?.fullName ?? this.currentUser()?.displayName ?? 'You';
  });

  // ── Dates ─────────────────────────────────────────────────────────────────────────────────────────────────────────
  /** Today in the place's calendar time zone (the latest day a source date may be). */
  protected readonly today = computed(() => todayInTimeZone(this.calendar()?.calendar.timeZoneId));
  protected readonly sourceDate = computed(() => committeeSourceDate(this.item().meetingDate, this.today()));
  /**
   * A project item's planned dates lie in its milestone's window (for General, the project's). `from` / `to` are
   * `yyyy-MM-dd` for the inputs' min / max; `fromIso` / `toIso` the API's midnight-UTC values, shown with the 'UTC'
   * zone — never the DatePipe on a date-only string (it reads it as local midnight: the day before west of UTC).
   */
  protected readonly window = computed<{ from: string; to: string; fromIso: string; toIso: string; of: string } | null>(() => {
    const p = this.project();
    if (this.kind() !== 'project' || !p) return null;
    const m = this.milestones()?.milestones.find(x => x.milestoneId === this.milestoneId());
    const [fromIso, toIso, of] = m
      ? [m.plannedStartDate, m.plannedDueDate, 'the milestone']
      : [p.plannedStartDate, p.plannedEndDate, 'the project'];
    return { from: fromIso.slice(0, 10), to: toIso.slice(0, 10), fromIso, toIso, of };
  });
  protected readonly namedMilestones = computed(() => (this.milestones()?.milestones ?? []).filter(m => !m.isGeneral));

  // ── Save ──────────────────────────────────────────────────────────────────────────────────────────────────────────
  protected readonly saving = signal(false);
  protected readonly tried = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly titleLength = computed(() => this.formValue().title.length);
  protected readonly descriptionLength = computed(() => this.formValue().description.length);
  protected readonly datesReversed = computed(() => {
    const v = this.formValue();
    return !!(v.startDate && v.dueDate && v.dueDate < v.startDate);
  });
  /** Nothing can be created: no place where the caller may create and be assigned. */
  protected readonly noPlace = computed(() =>
    this.placesState() === 'ready' && !this.workspaces().length && !this.hasProjects());

  constructor() {
    this.form.controls.startDate.addValidators(workingDayValidator(() => this.calendar(), () => null, 'Planned start'));
    this.form.controls.dueDate.addValidators(workingDayValidator(() => this.calendar(), () => null, 'Planned end'));
    effect(() => {
      this.calendar();
      untracked(() => {
        this.form.controls.startDate.updateValueAndValidity({ emitEvent: false });
        this.form.controls.dueDate.updateValueAndValidity({ emitEvent: false });
      });
    });
    this.form.valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.formValue.set(this.form.getRawValue()));
    this.form.controls.workspaceId.valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(id => { if (this.kind() === 'workspace') this.placeChanged(id || null); });
    this.form.controls.milestoneId.valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(id => this.milestoneId.set(id));
    this.searches.pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef))
      .subscribe(term => this.loadProjects(term, 1));
    this.destroyRef.onDestroy(() => { this.resultsSub?.unsubscribe(); this.poolSub?.unsubscribe(); });
  }

  ngOnInit(): void {
    const row = this.item();
    this.form.patchValue({
      title: row.suggestedTitle,
      description: row.suggestedDescription,
      priority: toActionPriority(row.suggestedPriority) ?? ActionPriority.Medium,
      dueDate: row.dueDate ? row.dueDate.slice(0, 10) : '',
    }, { emitEvent: false });
    this.formValue.set(this.form.getRawValue());
    this.loadPlaces();
    afterNextRender(() => {
      this.opened.set(true);
      this.focus('cm-convert-heading');
    }, { injector: this.injector });
  }

  // ── Places ────────────────────────────────────────────────────────────────────────────────────────────────────────

  private loadPlaces(): void {
    this.placesState.set('loading');
    this.placesError.set(null);
    forkJoin({ workspaces: this.inbox.workspaceTargets(), projects: this.inbox.projectTargets('', 1) })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ workspaces, projects }) => {
          this.workspaces.set(workspaces);
          this.hasProjects.set(projects.totalCount > 0);
          this.results.set(projects.items);
          this.resultsTotal.set(projects.totalCount);
          this.resultsPage = projects.page;
          this.placesState.set('ready');
          // A workspace when there is one, else a project; the only workspace is chosen for the user.
          this.kind.set(workspaces.length || !projects.totalCount ? 'workspace' : 'project');
          if (workspaces.length === 1) this.form.controls.workspaceId.setValue(workspaces[0].workspaceId);
        },
        error: err => {
          this.placesState.set('failed');
          this.placesError.set(showErrorHere(err) ?? 'The places where you can create the action could not be loaded.');
        },
      });
  }

  protected retryPlaces(): void {
    this.loadPlaces();
  }

  protected chooseKind(kind: 'workspace' | 'project'): void {
    if (this.kind() === kind) return;
    this.kind.set(kind);
    this.error.set(null);
    if (kind === 'workspace') {
      this.project.set(null);
      this.milestones.set(null);
      this.form.controls.milestoneId.setValue('');
      this.placeChanged(this.form.controls.workspaceId.value || null);
    } else {
      this.placeChanged(null);
    }
  }

  protected onSearch(event: Event): void {
    const term = (event.target as HTMLInputElement).value;
    this.search.set(term);
    this.searches.next(term.trim());
  }

  private loadProjects(term: string, page: number): void {
    this.resultsSub?.unsubscribe();
    this.resultsState.set('loading');
    this.resultsError.set(null);
    this.resultsSub = this.inbox.projectTargets(term, page).subscribe({
      next: res => {
        this.resultsPage = res.page;
        this.results.set(page === 1 ? res.items : [...this.results(), ...res.items]);
        this.resultsTotal.set(res.totalCount);
        this.resultsState.set('ready');
      },
      error: err => {
        this.resultsState.set('failed');
        this.resultsError.set(showErrorHere(err) ?? 'The projects could not be loaded.');
      },
    });
  }

  protected moreProjects(): void {
    this.loadProjects(this.search().trim(), this.resultsPage + 1);
  }

  protected retryProjects(): void {
    this.loadProjects(this.search().trim(), 1);
  }

  protected readonly resultsStatus = computed(() => {
    switch (this.resultsState()) {
      case 'loading': return 'Looking for projects…';
      case 'failed': return '';
      default: {
        const total = this.resultsTotal();
        if (!total) return this.search().trim() ? 'No project you can add to matches.' : 'There is no project you can add this action to.';
        const shown = this.results().length;
        return shown < total ? `Showing ${shown} of ${total} projects.` : total === 1 ? '1 project.' : `${total} projects.`;
      }
    }
  });

  protected chooseProject(p: ProjectTarget): void {
    this.project.set(p);
    this.milestones.set(null);
    this.milestonesError.set(null);
    this.form.controls.milestoneId.setValue('');
    this.placeChanged(p.workspaceId, { projectId: p.projectId });
    this.inbox.milestones(p.projectId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: m => { if (this.project()?.projectId === p.projectId) this.milestones.set(m); },
      error: err => {
        if (this.project()?.projectId === p.projectId) {
          this.milestonesError.set(showErrorHere(err) ?? "The project's milestones could not be loaded; the action goes to the General milestone.");
        }
      },
    });
    afterNextRender(() => this.focus('cm-convert-project-chosen'), { injector: this.injector });
  }

  protected changeProject(): void {
    this.project.set(null);
    this.milestones.set(null);
    this.form.controls.milestoneId.setValue('');
    this.placeChanged(null);
    afterNextRender(() => this.focus('cm-convert-project-search'), { injector: this.injector });
  }

  /** The place changed: its calendar and its pool; chosen people outside the new pool are dropped. */
  private placeChanged(workspaceId: string | null, project?: { projectId: string }): void {
    this.workspaceId.set(workspaceId);
    this.poolSub?.unsubscribe();
    this.poolNote.set(null);
    if (!workspaceId) {
      this.pool.set(null);
      this.poolState.set('idle');
      return;
    }
    this.poolState.set('loading');
    this.poolSub = this.inbox.assignees(project ?? { workspaceId }).subscribe({
      next: list => {
        const pool = userListOptions(list);
        this.pool.set(pool);
        this.poolState.set('ready');
        const ids = new Set(pool.map(p => p.userId.toLowerCase()));
        const kept = this.others().filter(a => ids.has(a.userId.toLowerCase()));
        if (kept.length < this.others().length) {
          this.others.set(kept);
          this.poolNote.set('People who cannot be assigned in the new place were removed.');
        }
      },
      error: err => {
        this.pool.set([]);
        this.poolState.set('failed');
        this.poolNote.set(showErrorHere(err) ?? 'The people who can be assigned could not be loaded.');
      },
    });
  }

  // ── Save ──────────────────────────────────────────────────────────────────────────────────────────────────────────

  protected save(): void {
    if (this.saving()) return;
    this.tried.set(true);
    this.error.set(null);
    this.form.markAllAsTouched();
    const problem = this.firstProblem();
    if (problem) {
      if (problem.message) this.error.set(problem.message);
      afterNextRender(() => this.focus(problem.focus), { injector: this.injector });
      return;
    }

    const v = this.form.getRawValue();
    const project = this.kind() === 'project' ? this.project() : null;
    const body = committeeConvertBody({
      kind: project ? 'project' : 'workspace',
      workspaceId: v.workspaceId,
      projectId: project?.projectId ?? '',
      milestoneId: project ? v.milestoneId : '',
      title: v.title,
      description: v.description,
      startDate: v.startDate,
      dueDate: v.dueDate,
      priority: v.priority,
      otherAssigneeIds: this.others().map(o => o.userId),
      tags: this.tags(),
    }, this.myId());

    const inboxId = this.item().inboxId;
    this.saving.set(true);
    this.inbox.convert(inboxId, body).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: result => {
        this.saving.set(false);
        this.toast.success(`${result.actionItem.actionId} was created from the committee action.`);
        this.converted.emit(result);
      },
      error: (err: HttpErrorResponse) => {
        const reason = showErrorHere(err) ?? 'The action item could not be created.';
        if (err?.status === 404 || err?.status === 409) this.checkStillOpen(inboxId, reason);
        else this.refused(reason);
      },
    });
  }

  /** After a 404 / 409: is the row still open? Gone → it leaves the list; open → the create was refused. */
  private checkStillOpen(inboxId: number, reason: string): void {
    this.inbox.isOpen(inboxId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: state => {
        if (state.open) this.refused(reason);
        else {
          this.saving.set(false);
          this.gone.emit({ inboxId, message: reason, totalCount: state.totalCount });
        }
      },
      error: err => {
        showErrorHere(err);
        this.refused(reason);
      },
    });
  }

  private refused(reason: string): void {
    this.saving.set(false);
    this.error.set(reason);
    afterNextRender(() => this.focus('cm-convert-error'), { injector: this.injector });
  }

  /** The first thing to fix, in the form's order: where focus goes and, when no field says it, the sentence. */
  private firstProblem(): { focus: string; message?: string } | null {
    const c = this.form.controls;
    if (this.placesState() !== 'ready' || this.noPlace()) {
      return { focus: 'cm-convert-error', message: 'There is no place to create the action in yet.' };
    }
    if (this.kind() === 'workspace') {
      if (!c.workspaceId.value || !this.workspaces().some(w => w.workspaceId === c.workspaceId.value)) {
        return { focus: 'cm-convert-workspace' };
      }
    } else if (!this.project()) {
      return { focus: 'cm-convert-project-search' };
    }
    if (c.title.invalid || !c.title.value.trim()) return { focus: 'cm-convert-title' };
    if (c.dueDate.hasError('required')) return { focus: 'cm-convert-end' };
    if (this.datesReversed()) return { focus: 'cm-convert-end' };
    const dates = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start', value: c.startDate.value },
      { field: 'Planned end', value: c.dueDate.value },
    ]);
    if (dates) return { focus: c.startDate.hasError('nonWorkingDay') ? 'cm-convert-start' : 'cm-convert-end', message: dates };
    const tagProblem = tagsProblem(this.tags());
    if (tagProblem) return { focus: 'cm-convert-tags', message: tagProblem };
    return null;
  }

  // ── Closing and keyboard ──────────────────────────────────────────────────────────────────────────────────────────

  protected close(): void {
    if (this.saving()) return;
    this.closed.emit();
  }

  @HostListener('document:keydown.escape')
  protected onEscape(): void {
    this.close();
  }

  /** Tab stays inside the open drawer (it is modal). */
  protected onKeydown(event: KeyboardEvent): void {
    if (event.key !== 'Tab') return;
    const panel = this.host.nativeElement.querySelector<HTMLElement>('.cm-drawer');
    if (!panel) return;
    const focusable = [...panel.querySelectorAll<HTMLElement>(
      'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])',
    )].filter(el => el.offsetParent !== null || el === document.activeElement);
    if (!focusable.length) return;
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    if (event.shiftKey && document.activeElement === first) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && document.activeElement === last) {
      event.preventDefault();
      first.focus();
    }
  }

  protected invalid(name: 'title' | 'dueDate'): boolean {
    const control = this.form.controls[name];
    return (control.invalid || (name === 'title' && !control.value.trim())) && (control.touched || this.tried());
  }

  private focus(id: string): void {
    this.host.nativeElement.querySelector<HTMLElement>(`#${id}`)?.focus({ preventScroll: true });
  }
}
