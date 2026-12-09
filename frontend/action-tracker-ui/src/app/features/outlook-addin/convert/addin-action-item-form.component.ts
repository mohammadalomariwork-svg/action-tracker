import { DOCUMENT } from '@angular/common';
import {
  Component, DestroyRef, ElementRef, Injector, OnInit, afterNextRender, computed, effect, inject, input, output, signal,
  untracked, viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Subject, Subscription, debounceTime, distinctUntilChanged } from 'rxjs';
import { showErrorHere } from '../../../core/http/server-reason';
import { ActionPriority, ActionStatus } from '../../../core/models/action-item.model';
import { PersonOption } from '../../../models/project-people.model';
import { injectWorkspaceCalendar } from '../../../services/workspace-calendar.service';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PersonPickerComponent } from '../../../shared/components/person-picker/person-picker.component';
import { TagInputComponent } from '../../../shared/components/tag-input/tag-input.component';
import { WorkingDayHintComponent } from '../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../shared/components/working-days/working-days.component';
import { userListOptions } from '../../../shared/utils/project-people.util';
import { cleanTags, tagsProblem } from '../../../shared/utils/tag-rules.util';
import { nonWorkingDatesMessage, workingDayValidator } from '../../../shared/validators/working-day.validator';
import {
  AddressMatch, EmailActionItemResult, EmailLinkRecord, ProjectTarget, ProjectTargetMilestones, WorkspaceTarget,
} from '../models/outlook-addin.models';
import { OutlookEmail } from '../models/outlook-mail.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { AddinSessionService } from '../services/addin-session.service';
import { OutlookAddinApiService } from '../services/outlook-addin-api.service';
import {
  AddinConvertRunner, ConvertResultView, ResultFile, outcomeMessage, recoveredResult,
} from './addin-convert-runner';
import { AddinFileListComponent } from './addin-file-list.component';
import {
  DESCRIPTION_LIMIT, TITLE_MAX_LENGTH, cleanSubject, dayOf, duplicateMessage, duplicateOf, emailPayload,
  preferredWorkspace, rememberWorkspace, rememberedWorkspace, requiredText, shortDay, suggestionAddresses,
} from './convert-email';

export type ActionItemFormMode = 'standalone' | 'project';

const PRIORITIES: { value: ActionPriority; label: string }[] = [
  { value: ActionPriority.Low, label: 'Low' },
  { value: ActionPriority.Medium, label: 'Medium' },
  { value: ActionPriority.High, label: 'High' },
  { value: ActionPriority.Critical, label: 'Critical' },
];

type LoadState = 'idle' | 'loading' | 'ready' | 'failed';

/**
 * WO-2026-13 O-5, forms 1 and 2: **Create action item** (`standalone`: a workspace from `targets/workspaces`, the last
 * one used remembered per user) and **Add action item to a project** (`project`: a project from `targets/projects`, its
 * milestone — General preselected, the dates limited to the milestone's window —, the workspace fixed to the project's).
 *
 * Defaults from the e-mail: title = the subject without "RE:" / "FW:", description = the body text. Assignees from the
 * place's pool (`targets/assignees` — the web forms' pool), with the sender and recipients who are in it offered as
 * one-tap suggestions (Q7: nobody is assigned automatically). For a project reached only through a project role the
 * calendar and the pool come through the project and tags have no suggestions; no workspace route is called.
 *
 * The web app's pickers and validators do the field work (`app-person-picker`, `app-tag-input`,
 * `app-working-day-hint`, `workingDayValidator`, `tagsProblem`); the server decides, and its reason is shown on the form,
 * which keeps its content. Create: the duplicate notice (Q8), the ticked files read from Outlook, one request.
 */
@Component({
  selector: 'app-addin-action-item-form',
  standalone: true,
  imports: [
    ReactiveFormsModule, PersonPickerComponent, TagInputComponent, WorkingDayHintComponent, WorkingDaysComponent,
    ConfirmDialogComponent, AddinFileListComponent,
  ],
  providers: [AddinConvertRunner],
  templateUrl: './addin-action-item-form.component.html',
})
export class AddinActionItemFormComponent implements OnInit {
  readonly email = input.required<OutlookEmail>();
  readonly mode = input.required<ActionItemFormMode>();
  /** The record was created (or found after a lost answer). */
  readonly created = output<ConvertResultView>();

  private readonly api = inject(OutlookAddinApiService);
  protected readonly session = inject(AddinSessionService);
  private readonly forms = inject(AddinFormState);
  protected readonly runner = inject(AddinConvertRunner);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly storage = inject(DOCUMENT).defaultView?.localStorage ?? null;
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly dupDialog = viewChild.required<ConfirmDialogComponent>('dupDialog');

  protected readonly priorities = PRIORITIES;
  protected readonly descriptionLimit = DESCRIPTION_LIMIT;
  protected readonly titleMax = TITLE_MAX_LENGTH;

  protected readonly form = inject(FormBuilder).nonNullable.group({
    workspaceId: [''],
    title: ['', [requiredText, Validators.maxLength(TITLE_MAX_LENGTH)]],
    description: [''],
    priority: [ActionPriority.Medium as ActionPriority, Validators.required],
    startDate: [''],
    dueDate: ['', Validators.required],
    /** '' = the General milestone (made when the item is saved, if the project has none yet). */
    milestoneId: [''],
  });

  // ── Where: a workspace (form 1) or a project (form 2) ─────────────────────────────────────────────────────────────
  protected readonly targets = signal<WorkspaceTarget[] | null>(null);
  protected readonly targetsError = signal<string | null>(null);

  protected readonly project = signal<ProjectTarget | null>(null);
  protected readonly search = signal('');
  protected readonly results = signal<ProjectTarget[]>([]);
  protected readonly resultsTotal = signal(0);
  protected readonly resultsState = signal<LoadState>('idle');
  protected readonly resultsError = signal<string | null>(null);
  private resultsPage = 1;
  private readonly searches = new Subject<string>();
  private resultsSub: Subscription | null = null;

  protected readonly milestones = signal<ProjectTargetMilestones | null>(null);
  protected readonly milestonesError = signal<string | null>(null);

  /** The workspace the item goes into: chosen (form 1), or the project's (form 2). */
  protected readonly workspaceId = signal<string | null>(null);
  /** A project reached only through a project role: calendar and pool through the project, no workspace route. */
  private readonly viaProject = computed(() => {
    const p = this.project();
    return this.mode() === 'project' && p && !p.canOpenWorkspace ? p.projectId : null;
  });
  protected readonly calendar = injectWorkspaceCalendar(() => this.workspaceId(), () => this.viaProject());
  /** Tag suggestions come from the workspace — not for a project reached only through a project role (D5). */
  protected readonly tagWorkspace = computed(() =>
    this.mode() === 'project' ? (this.project()?.canOpenWorkspace ? this.project()!.workspaceId : null) : this.workspaceId());

  // ── People, tags, files ───────────────────────────────────────────────────────────────────────────────────────────
  protected readonly pool = signal<PersonOption[] | null>(null);
  protected readonly poolState = signal<LoadState>('idle');
  protected readonly poolNote = signal<string | null>(null);
  private readonly matches = signal<AddressMatch[]>([]);
  protected readonly assignees = signal<PersonOption[]>([]);
  protected readonly tags = signal<string[]>([]);
  protected readonly ticked = signal<string[]>([]);
  private poolSub: Subscription | null = null;

  /** Q7: the sender and recipients who are in the pool and not chosen yet, sender first. */
  protected readonly suggestions = computed<PersonOption[]>(() => {
    const pool = this.pool() ?? [];
    const chosen = new Set(this.assignees().map(a => a.userId.toLowerCase()));
    const out: PersonOption[] = [];
    for (const m of this.matches()) {
      if (!m.assignable || !m.userId || chosen.has(m.userId.toLowerCase())) continue;
      if (out.some(o => o.userId.toLowerCase() === m.userId!.toLowerCase())) continue;
      out.push(pool.find(p => p.userId.toLowerCase() === m.userId!.toLowerCase())
        ?? { userId: m.userId, fullName: m.userName ?? m.email, email: m.email });
    }
    return out;
  });

  // ── Dates: the milestone's window (form 2) ────────────────────────────────────────────────────────────────────────
  private readonly milestoneId = signal('');
  /** The planned window the item's dates must lie in: the chosen milestone's; for General, the project's. */
  protected readonly window = computed<{ from: string; to: string; of: string } | null>(() => {
    const p = this.project();
    if (this.mode() !== 'project' || !p) return null;
    const m = this.milestones()?.milestones.find(x => x.milestoneId === this.milestoneId());
    return m
      ? { from: dayOf(m.plannedStartDate), to: dayOf(m.plannedDueDate), of: 'the milestone' }
      : { from: dayOf(p.plannedStartDate), to: dayOf(p.plannedEndDate), of: 'the project' };
  });
  protected readonly windowHint = computed(() => {
    const w = this.window();
    return w ? `Planned dates between ${shortDay(w.from)} and ${shortDay(w.to)} (${w.of}'s planned dates).` : '';
  });
  /** Named milestones; the General one is the first option. */
  protected readonly namedMilestones = computed(() => (this.milestones()?.milestones ?? []).filter(m => !m.isGeneral));

  // ── State of Create ───────────────────────────────────────────────────────────────────────────────────────────────
  protected readonly tried = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly dupMessage = signal('');
  private pendingBefore: EmailLinkRecord[] | null = null;
  private readonly formValue = signal(this.form.getRawValue());

  protected readonly limits = computed(() => this.session.context()?.documents ?? null);
  protected readonly descriptionLength = computed(() => this.formValue().description.length);
  protected readonly titleLength = computed(() => this.formValue().title.length);

  // ── Dirty: anything the user changed, compared with the values the form opened with ───────────────────────────────
  private baseline = '';
  private applying = false;

  constructor() {
    this.form.controls.startDate.addValidators(
      workingDayValidator(() => this.calendar(), () => null, 'Planned start'));
    this.form.controls.dueDate.addValidators(
      workingDayValidator(() => this.calendar(), () => null, 'Planned end'));

    // Re-run the date checks when the calendar arrives or the place changes.
    effect(() => {
      this.calendar();
      untracked(() => {
        this.form.controls.startDate.updateValueAndValidity({ emitEvent: false });
        this.form.controls.dueDate.updateValueAndValidity({ emitEvent: false });
      });
    });
    effect(() => {
      this.project(); this.assignees(); this.tags(); this.ticked();
      untracked(() => this.check());
    });

    this.form.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      this.formValue.set(this.form.getRawValue());
      this.check();
    });
    this.form.controls.workspaceId.valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(id => { if (this.mode() === 'standalone') this.placeChanged(id || null); });
    this.form.controls.milestoneId.valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(id => this.milestoneId.set(id));

    this.searches.pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef))
      .subscribe(term => this.loadProjects(term, 1));
    this.destroyRef.onDestroy(() => { this.resultsSub?.unsubscribe(); this.poolSub?.unsubscribe(); });
  }

  ngOnInit(): void {
    const email = this.email();
    this.form.patchValue({ title: cleanSubject(email), description: email.bodyText ?? '' }, { emitEvent: false });
    this.formValue.set(this.form.getRawValue());
    this.baseline = this.snapshot();
    if (this.mode() === 'standalone') this.loadWorkspaces();
    else this.loadProjects('', 1);
  }

  // ── Loading ───────────────────────────────────────────────────────────────────────────────────────────────────────

  private loadWorkspaces(): void {
    this.targetsError.set(null);
    this.api.workspaceTargets('actionItem').pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: list => {
        this.targets.set(list);
        const userId = this.session.context()?.user.userId ?? '';
        const preferred = preferredWorkspace(list, rememberedWorkspace(this.storage, userId, 'actionItem'));
        if (preferred && !this.form.controls.workspaceId.value) {
          this.applyDefault(() => this.form.controls.workspaceId.setValue(preferred));
        }
      },
      error: err => {
        this.targets.set([]);
        this.targetsError.set(showErrorHere(err) ?? 'The workspaces could not be loaded.');
      },
    });
  }

  protected retryWorkspaces(): void {
    this.targets.set(null);
    this.loadWorkspaces();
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
    this.resultsSub = this.api.projectTargets(term, page).subscribe({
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
      case 'ready': {
        const total = this.resultsTotal();
        if (!total) return this.search().trim() ? 'No project you can add to matches.' : 'There is no project you can add an action item to.';
        const shown = this.results().length;
        return shown < total ? `Showing ${shown} of ${total} projects.` : total === 1 ? '1 project.' : `${total} projects.`;
      }
      default: return '';
    }
  });

  protected chooseProject(p: ProjectTarget): void {
    this.project.set(p);
    this.milestones.set(null);
    this.milestonesError.set(null);
    this.form.controls.milestoneId.setValue('');
    this.workspaceId.set(p.workspaceId);
    this.loadPool({ projectId: p.projectId });
    this.api.milestones(p.projectId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: m => { if (this.project()?.projectId === p.projectId) this.milestones.set(m); },
      error: err => {
        if (this.project()?.projectId === p.projectId) {
          this.milestonesError.set(showErrorHere(err) ?? "The project's milestones could not be loaded; the item goes to the General milestone.");
        }
      },
    });
    afterNextRender(() => this.focus('addin-ai-project-chosen'), { injector: this.injector });
  }

  protected changeProject(): void {
    this.project.set(null);
    this.milestones.set(null);
    this.workspaceId.set(null);
    this.pool.set(null);
    this.poolState.set('idle');
    this.matches.set([]);
    this.assignees.set([]);
    this.form.controls.milestoneId.setValue('');
    if (this.resultsState() !== 'ready') this.retryProjects();
    afterNextRender(() => this.focus('addin-ai-project-search'), { injector: this.injector });
  }

  private placeChanged(workspaceId: string | null): void {
    this.workspaceId.set(workspaceId);
    if (workspaceId) this.loadPool({ workspaceId });
    else {
      this.pool.set(null);
      this.poolState.set('idle');
      this.matches.set([]);
    }
  }

  /** The place's assignee pool and the e-mail's addresses in it; chosen people outside the new pool are dropped. */
  private loadPool(place: { workspaceId: string } | { projectId: string }): void {
    this.poolSub?.unsubscribe();
    this.poolState.set('loading');
    this.poolNote.set(null);
    this.poolSub = this.api.assignees(place, suggestionAddresses(this.email())).subscribe({
      next: res => {
        const pool = userListOptions(res.pool);
        this.pool.set(pool);
        this.matches.set(res.addresses ?? []);
        this.poolState.set('ready');
        const ids = new Set(pool.map(p => p.userId.toLowerCase()));
        const kept = this.assignees().filter(a => ids.has(a.userId.toLowerCase()));
        if (kept.length < this.assignees().length) {
          this.assignees.set(kept);
          this.poolNote.set('Assignees who are not part of the new place were removed. Choose the assignees again.');
        }
      },
      error: err => {
        this.pool.set([]);
        this.matches.set([]);
        this.poolState.set('failed');
        this.poolNote.set(showErrorHere(err) ?? 'The people who can be assigned could not be loaded.');
      },
    });
  }

  protected addAssignee(person: PersonOption): void {
    this.assignees.update(list => [...list, person]);
  }

  // ── Create ────────────────────────────────────────────────────────────────────────────────────────────────────────

  protected async create(): Promise<void> {
    if (this.runner.busy()) return;
    this.tried.set(true);
    this.error.set(null);
    this.form.markAllAsTouched();
    const problem = this.firstProblem();
    if (problem) {
      if (problem.message) this.error.set(problem.message);
      afterNextRender(() => this.focus(problem.focus), { injector: this.injector });
      return;
    }

    this.runner.start('Checking what was already made from this e-mail…');
    const before = await this.runner.records(this.email());
    const duplicate = before ? duplicateOf(before, 'ActionItem') : null;
    if (duplicate) {
      this.runner.stop();
      this.pendingBefore = before;
      this.dupMessage.set(duplicateMessage(duplicate));
      this.dupDialog().open();
      return;
    }
    await this.send(before);
  }

  protected onDuplicate(confirmed: boolean): void {
    if (confirmed) {
      this.runner.start('Creating…');
      void this.send(this.pendingBefore);
    } else {
      afterNextRender(() => this.focus('addin-create'), { injector: this.injector });
    }
  }

  private async send(before: EmailLinkRecord[] | null): Promise<void> {
    const email = this.email();
    const v = this.form.getRawValue();
    const project = this.mode() === 'project' ? this.project() : null;
    const workspaceId = project ? project.workspaceId : v.workspaceId;
    const attachments = (email.attachments ?? []).filter(a => this.ticked().includes(a.id));
    const { files, unread } = await this.runner.readFiles(email, attachments);

    const tags = cleanTags(this.tags());
    const request = this.api.convertActionItem({
      title: v.title.trim(),
      description: v.description,
      workspaceId,
      ...(project ? { projectId: project.projectId } : {}),
      ...(project && v.milestoneId ? { milestoneId: v.milestoneId } : {}),
      assigneeIds: this.assignees().map(a => a.userId),
      priority: Number(v.priority) as ActionPriority,
      status: ActionStatus.ToDo,
      startDate: v.startDate || null,
      dueDate: v.dueDate,
      progress: 0,
      ...(tags.length ? { tags } : {}),
      email: emailPayload(email),
    }, files);

    const base = this.session.context()?.webAppBaseUrl ?? '';
    const outcome = await this.runner.send('ActionItem', request, email, before,
      (r: EmailActionItemResult) => resultOf(r, base, unread), recoveredResult);
    this.runner.stop();
    if (outcome.kind === 'created') {
      if (!project) rememberWorkspace(this.storage, this.session.context()?.user.userId ?? '', 'actionItem', workspaceId);
      this.forms.setDirty(false);
      this.created.emit(outcome.view);
      return;
    }
    this.error.set(outcomeMessage(outcome, 'ActionItem'));
    afterNextRender(() => this.focus('addin-create-error'), { injector: this.injector });
  }

  /** The first thing to fix, in the form's order: where to put focus and, when no field shows it, the sentence. */
  private firstProblem(): { focus: string; message?: string } | null {
    const c = this.form.controls;
    if (this.mode() === 'standalone' && !c.workspaceId.value) return { focus: 'addin-ai-workspace' };
    if (this.mode() === 'project' && !this.project()) return { focus: 'addin-ai-project-search' };
    if (c.title.invalid) return { focus: 'addin-convert-first' };
    const dates = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start', value: c.startDate.value },
      { field: 'Planned end', value: c.dueDate.value },
    ]);
    if (c.dueDate.hasError('required')) return { focus: 'addin-ai-end' };
    if (dates) return { focus: c.startDate.hasError('nonWorkingDay') ? 'addin-ai-start' : 'addin-ai-end', message: dates };
    if (!this.assignees().length) return { focus: 'addin-ai-assignees' };
    const tagProblem = tagsProblem(this.tags());
    if (tagProblem) return { focus: 'addin-ai-tags', message: tagProblem };
    return null;
  }

  // ── Helpers ───────────────────────────────────────────────────────────────────────────────────────────────────────

  protected invalid(name: 'title' | 'dueDate'): boolean {
    const control = this.form.controls[name];
    return control.invalid && (control.touched || this.tried());
  }

  private snapshot(): string {
    return JSON.stringify([
      this.form.getRawValue(), this.project()?.projectId ?? null, this.assignees().map(a => a.userId), this.tags(), this.ticked(),
    ]);
  }

  /** A value the form set itself (a preselected workspace): not a change by the user. */
  private applyDefault(apply: () => void): void {
    const wasDirty = this.forms.dirty();
    this.applying = true;
    try { apply(); } finally { this.applying = false; }
    if (!wasDirty) this.baseline = this.snapshot();
    this.check();
  }

  private check(): void {
    if (this.applying) return;
    this.forms.setDirty(this.snapshot() !== this.baseline);
  }

  private focus(id: string): void {
    this.host.nativeElement.querySelector<HTMLElement>(`#${id}`)?.focus();
  }
}

function resultOf(r: EmailActionItemResult, base: string, unread: ResultFile[]): ConvertResultView {
  return {
    type: 'ActionItem',
    code: r.actionItem.actionId,
    title: r.actionItem.title,
    url: `${base}/actions/${r.actionItem.id}/view`,
    statusLabel: r.actionItem.statusLabel,
    files: [
      ...r.files.map(f => ({ name: f.fileName, size: f.size, attached: f.status === 'attached', reason: f.reason ?? null })),
      ...unread,
    ],
    descriptionCut: r.descriptionCut,
    emailTextCut: r.emailTextCut,
    recovered: false,
  };
}
