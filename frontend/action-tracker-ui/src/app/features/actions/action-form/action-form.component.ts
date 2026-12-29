import {
  Component, OnInit, OnDestroy, ChangeDetectionStrategy,
  inject, signal, computed, effect, untracked,
} from '@angular/core';
import { Router, ActivatedRoute, RouterLink } from '@angular/router';
import {
  ReactiveFormsModule, FormBuilder, FormGroup,
  Validators, AbstractControl,
} from '@angular/forms';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { Subject, takeUntil } from 'rxjs';

import { ActionItemService } from '../../../core/services/action-item.service';
import { ToastService }      from '../../../core/services/toast.service';
import { WorkspaceService }  from '../../workspaces/services/workspace.service';
import { ProjectPeopleService } from '../../../services/project-people.service';
import { WorkflowService }   from '../../../services/workflow.service';

import {
  ActionItem, ActionItemCreate,
  ActionStatus, ActionPriority, AssignableUser,
} from '../../../core/models/action-item.model';
import {
  WorkflowRequest,
  CreateDateChangeRequest,
  CreateStatusChangeRequest,
  WORKFLOW_STATUS_CONFIG,
  WORKFLOW_TYPE_LABELS,
} from '../../../models/workflow.model';
import { WorkspaceList }     from '../../workspaces/models/workspace.model';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
import { BreadcrumbComponent } from '../../../shared/components/breadcrumb/breadcrumb.component';
import { WorkingDayHintComponent } from '../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../shared/components/working-days/working-days.component';
import { nonWorkingDatesMessage, workingDayValidator } from '../../../shared/validators/working-day.validator';
import { isInWorkspaceList } from '../../../shared/utils/workspace-list-access.util';
import { injectWorkspaceCalendar } from '../../../services/workspace-calendar.service';
import { actualDatesPatch, actualDatesProblem, todayInTimeZone, toDateInput } from '../../../shared/utils/actual-dates.util';
import { withCurrentStatus } from '../../../shared/utils/action-enum.util';
import { toActionItemUpdate } from '../../../shared/utils/action-item-payload.util';
import { TagInputComponent } from '../../../shared/components/tag-input/tag-input.component';
import { cleanTags, tagsPatch, tagsProblem } from '../../../shared/utils/tag-rules.util';
import { ActionSourceFieldsComponent } from '../../../shared/components/action-source-fields/action-source-fields.component';
import {
  ActionSourceForm, actionSourceCreate, actionSourceFormOf, actionSourcePatch, actionSourceProblem, emptyActionSourceForm,
} from '../../../shared/utils/action-source.util';

// ── Option lists ──────────────────────────────────────────────────────────────

export const PRIORITY_OPTIONS: { value: ActionPriority; label: string; color: string; dot: string }[] = [
  { value: ActionPriority.Critical, label: 'Critical', color: '#dc2626', dot: '🔴' },
  { value: ActionPriority.High,     label: 'High',     color: '#ea580c', dot: '🟠' },
  { value: ActionPriority.Medium,   label: 'Medium',   color: '#d97706', dot: '🟡' },
  { value: ActionPriority.Low,      label: 'Low',      color: '#059669', dot: '🟢' },
];

export const STATUS_OPTIONS: { value: ActionStatus; label: string }[] = [
  { value: ActionStatus.ToDo,       label: 'To Do'       },
  { value: ActionStatus.InProgress, label: 'In Progress' },
  { value: ActionStatus.InReview,   label: 'In Review'   },
  { value: ActionStatus.Done,       label: 'Done'        },
  { value: ActionStatus.Overdue,    label: 'Overdue'     },
];

const DESC_MAX = 5000;
const TODAY = new Date().toISOString().slice(0, 10);

import { ScheduleReasonComponent } from '../../../shared/components/schedule-reason/schedule-reason.component';
import { plannedDatesChanged, scheduleReasonProblem, scheduleReasonValue } from '../../../shared/utils/schedule-baseline.util';

@Component({
  selector: 'app-action-form',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, CommonModule, FormsModule, RouterLink, PageHeaderComponent, BreadcrumbComponent,
    WorkingDayHintComponent, WorkingDaysComponent, TagInputComponent, ScheduleReasonComponent, ActionSourceFieldsComponent,
  ],
  templateUrl: './action-form.component.html',
  styleUrl:    './action-form.component.scss',
})
export class ActionFormComponent implements OnInit, OnDestroy {
  private readonly fb            = inject(FormBuilder);
  private readonly route         = inject(ActivatedRoute);
  private readonly router        = inject(Router);
  private readonly actionSvc     = inject(ActionItemService);
  private readonly toastSvc      = inject(ToastService);
  private readonly workspaceSvc  = inject(WorkspaceService);
  private readonly peopleSvc    = inject(ProjectPeopleService);
  private readonly workflowSvc   = inject(WorkflowService);
  private readonly destroy$      = new Subject<void>();

  // ── State ─────────────────────────────────────────────
  readonly isEditMode   = signal(false);
  /** Tag names (WO-2026-11 A-5); sent on edit only when they changed. */
  readonly tags         = signal<string[]>([]);
  private originalTags: string[] = [];
  /** Source, reference and source date (WO-2026-12 F-5); sent on edit only when they changed. */
  readonly sourceType      = signal(emptyActionSourceForm().source);
  readonly sourceReference = signal('');
  readonly sourceDate      = signal('');
  originalSource: ActionSourceForm = emptyActionSourceForm();
  readonly editItem     = signal<ActionItem | null>(null);
  readonly teamMembers  = signal<AssignableUser[]>([]);
  readonly workspaces   = signal<WorkspaceList[]>([]);
  readonly saving       = signal(false);
  readonly loadingItem  = signal(false);

  // ── Workflow state ────────────────────────────────────
  readonly areDatesLocked      = signal(false);
  /**
   * WO-2026-11 P-4, per caller since P-4b: this caller cannot change the project item's planned
   * dates here (on an active project only its managers can) — read-only.
   */
  readonly projectDatesFrozen  = signal(false);
  /** P-4b: the request option for a project item whose planned dates this caller cannot change. */
  readonly canRequestDates = computed(() => {
    const item = this.editItem();
    return !!item?.projectId && this.projectDatesFrozen() && !!item.canRequestDateChange;
  });
  /** P-4b: reason kept with the schedule change after the project's baseline. */
  scheduleReason = '';
  readonly pendingRequests     = signal<WorkflowRequest[]>([]);
  readonly canReview           = signal(false);
  readonly showDateChangeDialog   = signal(false);
  readonly showStatusChangeDialog = signal(false);
  readonly dateChangeReason    = signal('');
  readonly statusChangeReason  = signal('');
  readonly selectedNewStatus   = signal<number | null>(null);
  readonly requestedNewStartDate = signal('');
  readonly requestedNewDueDate   = signal('');
  readonly showWorkflowHistory = signal(false);

  readonly WORKFLOW_STATUS_CONFIG = WORKFLOW_STATUS_CONFIG;
  readonly WORKFLOW_TYPE_LABELS   = WORKFLOW_TYPE_LABELS;

  /** Terminal statuses that standalone items cannot directly transition to */
  readonly RESTRICTED_STATUSES = [ActionStatus.Done, ActionStatus.Cancelled, ActionStatus.Deferred];

  readonly filteredStatusOptions = computed(() => {
    const item = this.editItem();
    const options = item?.isStandalone && this.isEditMode()
      ? STATUS_OPTIONS.filter(o => !this.RESTRICTED_STATUSES.includes(o.value))
      : STATUS_OPTIONS;
    return withCurrentStatus(options, item?.statusCode);
  });

  readonly pageTitle = computed(() => {
    const item = this.editItem();
    return item
      ? `Edit: ${item.actionId} – ${item.title}`
      : 'New Action Item';
  });

  readonly pageIcon = computed(() => this.isEditMode() ? 'bi bi-pencil-square' : 'bi bi-plus-circle');

  readonly descLength  = computed(() => (this.form?.get('description')?.value ?? '').length);
  readonly progressVal = computed(() => +(this.form?.get('progress')?.value ?? 0));

  // ── Constants exposed to template ─────────────────────
  readonly PRIORITY_OPTIONS = PRIORITY_OPTIONS;
  readonly STATUS_OPTIONS   = STATUS_OPTIONS;
  readonly ActionStatus     = ActionStatus;
  readonly DESC_MAX  = DESC_MAX;
  readonly TODAY     = TODAY;

  // ── Form ──────────────────────────────────────────────
  readonly form: FormGroup = this.fb.group({
    title:       ['', [Validators.required, Validators.maxLength(200)]],
    description: ['', [Validators.maxLength(DESC_MAX)]],
    workspaceId: ['', Validators.required],
    assigneeIds: [[] as string[], Validators.required],
    priority:    ['', Validators.required],
    status:      [ActionStatus.ToDo, Validators.required],
    startDate:   [''],
    dueDate:     ['', Validators.required],
    // Actual dates (WO-2026-11 A-1), edit mode only: never locked, no approval.
    actualStartDate: [''],
    actualEndDate:   [''],
    progress:    [0,  [Validators.min(0), Validators.max(100)]],
  });

  // ── Working calendar (WO-2026-11 C-3) ─────────────────
  readonly selectedWorkspaceId = toSignal(this.form.get('workspaceId')!.valueChanges, { initialValue: '' });
  /** Calendar of the chosen workspace: drives the date hints and the save guard. */
  readonly calendar = injectWorkspaceCalendar(
    () => this.selectedWorkspaceId(),
    () => null,
    () => this.itemRoutesId(this.selectedWorkspaceId() ?? ''));
  /**
   * WO-2026-16 SW-2b: the edited item's id while its own workspace is chosen and that workspace is not in the caller's
   * list — calendar and assignees then come through the item (the workspace's routes answer 404). Null otherwise.
   */
  itemRoutesId(workspaceId: string): string | null {
    const item = this.editItem();
    return item && item.workspaceId === workspaceId && !isInWorkspaceList(item) ? item.id : null;
  }
  /** The workspaces to choose from: the caller's list, and the edited item's own when it is not in it. */
  readonly workspaceChoices = computed<{ id: string; title: string }[]>(() => {
    const item = this.editItem();
    const list = this.workspaces();
    return item && !isInWorkspaceList(item) && !list.some(w => w.id === item.workspaceId)
      ? [{ id: item.workspaceId, title: item.workspaceTitle }, ...list] : list;
  });
  /** WO-2026-11 P-2: reached only through a project role — read-only tags without suggestions (D5). */
  readonly viaProjectRole = computed(() => !!this.editItem()?.viaProjectRole);
  /**
   * WO-2026-11 P-2: a project's action item stays in the project's workspace
   * (the server refuses a move with 400, or 403 through a project role).
   */
  readonly workspaceLocked = computed(() => !!this.editItem()?.projectId);
  /** Dates the item holds now (`yyyy-MM-dd`); unchanged dates are never flagged (Q8). */
  readonly originalStartDate = computed(() => this.editItem()?.startDate?.slice(0, 10) ?? null);
  readonly originalDueDate   = computed(() => this.editItem()?.dueDate?.slice(0, 10) ?? null);
  /** The source fields as one value (F-5). */
  sourceForm(): ActionSourceForm {
    return { source: this.sourceType(), reference: this.sourceReference(), date: this.sourceDate() };
  }
  /** Today in the workspace calendar's time zone: the latest day an actual date may be (A-1). */
  readonly today = computed(() => todayInTimeZone(this.calendar()?.calendar.timeZoneId));
  /** Re-runs the date validators when the calendar loads or the edited item arrives. */
  private readonly revalidateDates = effect(() => {
    this.calendar();
    this.originalStartDate();
    this.originalDueDate();
    untracked(() => {
      this.form.get('startDate')!.updateValueAndValidity({ emitEvent: false });
      this.form.get('dueDate')!.updateValueAndValidity({ emitEvent: false });
    });
  });

  // ── Lifecycle ─────────────────────────────────────────
  ngOnInit(): void {
    this.workspaceSvc.getWorkspaces().subscribe({
      next: r => this.workspaces.set((r.data ?? []).filter(w => w.isActive)),
      error: () => {},
    });

    this.form.get('workspaceId')!.valueChanges
      .pipe(takeUntil(this.destroy$))
      .subscribe((wsId: string) => this.onWorkspaceChange(wsId));

    const id = this.route.snapshot.paramMap.get('id');
    if (id) {
      this.isEditMode.set(true);
      this.loadForEdit(id);
    }

    this.wireValueChanges();

    this.form.get('startDate')!.addValidators(
      workingDayValidator(() => this.calendar(), () => this.originalStartDate(), 'Planned start'));
    this.form.get('dueDate')!.addValidators(
      workingDayValidator(() => this.calendar(), () => this.originalDueDate(), 'Planned end'));
  }

  private onWorkspaceChange(workspaceId: string): void {
    if (!workspaceId) {
      this.teamMembers.set([]);
      this.form.get('assigneeIds')!.setValue([]);
      return;
    }

    // A project's item (WO-2026-11 P-2): the workspace's assignable users plus
    // the project's team, or only the project's people through a project role (D4).
    const projectId = this.editItem()?.projectId;
    const viaItem = this.itemRoutesId(workspaceId);
    const source = viaItem ? this.peopleSvc.itemAssignableUsers(viaItem)
      : projectId ? this.peopleSvc.assignableUsers(projectId) : this.workspaceSvc.getAssignableUsers(workspaceId);
    source.subscribe({
      next: r => {
        const list = [...(r.data ?? [])];
        // Edit mode: keep already-selected assignees visible even if they're
        // no longer in the workspace's people lists.
        const item = this.editItem();
        if (item) {
          const knownIds = new Set(list.map(u => u.userId));
          for (const a of item.assignees) {
            if (!knownIds.has(a.userId)) {
              list.push({ userId: a.userId, userName: a.fullName, email: a.email, sources: [] });
            }
          }
        }
        this.teamMembers.set(list);

        // Drop any selected assignees that no longer qualify for the new workspace.
        const validIds = new Set(list.map(u => u.userId));
        const ctrl = this.form.get('assigneeIds')!;
        const current: string[] = ctrl.value ?? [];
        const filtered = current.filter(id => validIds.has(id));
        if (filtered.length < current.length) {
          ctrl.setValue(filtered);
          this.toastSvc.info('Assignees were cleared because the workspace changed — please select new assignees.');
        }
      },
      error: () => this.teamMembers.set([]),
    });
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  // ── Load for edit ─────────────────────────────────────
  private loadForEdit(id: string): void {
    this.loadingItem.set(true);
    this.actionSvc.getById(id).subscribe({
      next: r => {
        const item = r.data;

        // Block editing completed items
        if (item.statusCode === ActionStatus.Done) {
          this.toastSvc.error('Completed action items cannot be edited.');
          this.router.navigate(['/actions']);
          return;
        }

        // WO-2026-11 P-2: a viewer / sponsor, or a team member on someone else's item.
        if (item.canWork === false) {
          this.toastSvc.error('You can see this action item but not change it.');
          this.router.navigate(['/actions', item.id, 'view']);
          return;
        }

        // WO-2026-11 P-4: its project is Pending Approval, Completed or Cancelled.
        if (item.canEdit === false) {
          this.toastSvc.error('This action item\'s project does not accept changes now.');
          this.router.navigate(['/actions', item.id, 'view']);
          return;
        }

        this.editItem.set(item);
        this.originalTags = (item.tags ?? []).map(t => t.name);
        this.tags.set([...this.originalTags]);
        this.originalSource = actionSourceFormOf(item);
        this.sourceType.set(this.originalSource.source);
        this.sourceReference.set(this.originalSource.reference);
        this.sourceDate.set(this.originalSource.date);
        this.form.patchValue({
          title:       item.title,
          description: item.description,
          workspaceId: item.workspaceId,
          assigneeIds: item.assignees.map(a => a.userId),
          priority:    item.priorityCode,
          status:      item.statusCode,
          startDate:   item.startDate ? item.startDate.slice(0, 10) : '',
          dueDate:     item.dueDate.slice(0, 10),
          actualStartDate: toDateInput(item.actualStartDate),
          actualEndDate:   toDateInput(item.actualEndDate),
          progress:    item.progress,
          // isEscalated is managed from the detail view, not the form
        });
        if (item.projectId) this.form.get('workspaceId')!.disable({ emitEvent: false });
        this.loadingItem.set(false);

        this.projectDatesFrozen.set(!!item.plannedDatesFrozen);   // WO-2026-11 P-4

        // Workflow: lock dates for standalone items
        if (item.isStandalone) {
          this.areDatesLocked.set(true);
          this.loadWorkflowData(item.id);
        }
      },
      error: () => {
        this.loadingItem.set(false);
        this.toastSvc.error('Failed to load action item.');
        this.router.navigate(['/actions']);
      },
    });
  }

  // ── Workflow data loading ─────────────────────────────
  private loadWorkflowData(actionItemId: string): void {
    this.workflowSvc.getRequestsForActionItem(actionItemId).subscribe({
      next: r => this.pendingRequests.set(
        (r.data ?? []).filter(req => req.status === 'Pending')
      ),
      error: () => {},
    });
    this.workflowSvc.canReview(actionItemId).subscribe({
      next: canReview => this.canReview.set(canReview),
      error: () => {},
    });
  }

  /**
   * P-4b: an edit of a project item whose project has a baseline changes its planned dates —
   * the change is recorded (Schedule changes), with an optional reason.
   */
  datesRecorded(): boolean {
    const item = this.editItem();
    if (!item?.projectId || this.projectDatesFrozen() || !(item.baselineDueDate || item.addedAfterBaseline)) return false;
    const raw = this.form.getRawValue();
    return plannedDatesChanged({ start: item.startDate, end: item.dueDate }, { start: raw.startDate, end: raw.dueDate });
  }

  // ── Date change request ───────────────────────────────
  openDateChangeDialog(): void {
    const item = this.editItem();
    this.requestedNewStartDate.set(item?.startDate ? item.startDate.slice(0, 10) : '');
    this.requestedNewDueDate.set(item?.dueDate ? item.dueDate.slice(0, 10) : '');
    this.dateChangeReason.set('');
    this.showDateChangeDialog.set(true);
  }

  submitDateChangeRequest(): void {
    const item = this.editItem();
    if (!item) return;

    const dateProblem = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Requested planned start', value: this.requestedNewStartDate(), original: this.originalStartDate() },
      { field: 'Requested planned end',   value: this.requestedNewDueDate(),   original: this.originalDueDate() },
    ]);
    if (dateProblem) {
      this.toastSvc.error(dateProblem);
      return;
    }

    const dto: CreateDateChangeRequest = {
      actionItemId: item.id,
      newStartDate: this.requestedNewStartDate() || null,
      newDueDate: this.requestedNewDueDate() || null,
      reason: this.dateChangeReason().trim(),
    };

    this.workflowSvc.createDateChangeRequest(dto).subscribe({
      next: () => {
        this.toastSvc.success(item.projectId
          ? "Date change request sent to the project's managers."
          : 'Date change request submitted for approval.');
        this.showDateChangeDialog.set(false);
        this.loadWorkflowData(item.id);
      },
      error: err => {
        this.toastSvc.error(err?.error?.message ?? 'Failed to submit date change request.');
      },
    });
  }

  // ── Status change request ─────────────────────────────
  openStatusChangeDialog(): void {
    this.selectedNewStatus.set(null);
    this.statusChangeReason.set('');
    this.showStatusChangeDialog.set(true);
  }

  submitStatusChangeRequest(): void {
    const item = this.editItem();
    const newStatus = this.selectedNewStatus();
    if (!item || newStatus === null) return;

    const dto: CreateStatusChangeRequest = {
      actionItemId: item.id,
      newStatus: newStatus,
      reason: this.statusChangeReason().trim(),
    };

    this.workflowSvc.createStatusChangeRequest(dto).subscribe({
      next: () => {
        this.toastSvc.success('Status change request submitted for approval.');
        this.showStatusChangeDialog.set(false);
        this.loadWorkflowData(item.id);
      },
      error: err => {
        this.toastSvc.error(err?.error?.message ?? 'Failed to submit status change request.');
      },
    });
  }

  // ── Cross-field value change logic ────────────────────
  private wireValueChanges(): void {
    // Status → Done auto-sets progress to 100
    this.form.get('status')!.valueChanges
      .pipe(takeUntil(this.destroy$))
      .subscribe((status: ActionStatus) => {
        if (+status === ActionStatus.Done) {
          this.form.get('progress')!.setValue(100, { emitEvent: false });
        }
      });

    // Progress → 100 offers to set Status=Done
    this.form.get('progress')!.valueChanges
      .pipe(takeUntil(this.destroy$))
      .subscribe((val: number) => {
        if (+val === 100 && +this.form.get('status')!.value !== ActionStatus.Done) {
          if (confirm('Progress is 100%. Mark this action item as Done?')) {
            this.form.get('status')!.setValue(ActionStatus.Done, { emitEvent: false });
          }
        }
      });
  }

  // ── Assignee multi-select helpers ─────────────────────
  get selectedAssigneeIds(): string[] {
    return this.form.get('assigneeIds')!.value ?? [];
  }

  toggleAssignee(userId: string): void {
    const current = [...this.selectedAssigneeIds];
    const idx = current.indexOf(userId);
    if (idx >= 0) {
      current.splice(idx, 1);
    } else {
      current.push(userId);
    }
    this.form.get('assigneeIds')!.setValue(current);
    this.form.get('assigneeIds')!.markAsTouched();
  }

  isAssigneeSelected(userId: string): boolean {
    return this.selectedAssigneeIds.includes(userId);
  }

  // ── Actual dates (WO-2026-11 A-1) ─────────────────────
  /**
   * True when this save can set the actual end: editing, the status is Done,
   * and the move applies directly (a standalone item cannot pick Done here; its
   * move to Done goes for approval and the actual end is recorded then).
   */
  actualEndEditable(): boolean {
    return this.isEditMode()
      && +this.form.get('status')!.value === ActionStatus.Done
      && !this.editItem()?.isStandalone;
  }

  actualEndHint(): string {
    return this.editItem()?.isStandalone
      ? 'Recorded when the move to Done is approved.'
      : 'Recorded when the item moves to Done.';
  }

  actualDatesProblem(): string | null {
    if (!this.isEditMode()) return null;
    const endAllowed = this.actualEndEditable();
    return actualDatesProblem({
      start: this.form.get('actualStartDate')!.value ?? '',
      end: endAllowed ? this.form.get('actualEndDate')!.value ?? '' : '',
      doneAfterSave: endAllowed,
      today: this.today(),
    });
  }

  // ── Accessors ─────────────────────────────────────────
  ctrl(name: string): AbstractControl { return this.form.get(name)!; }

  isInvalid(name: string): boolean {
    const c = this.ctrl(name);
    return c.invalid && c.touched;
  }

  // ── Submit ────────────────────────────────────────────
  submit(): void {
    const raw = this.form.getRawValue();

    // Working-day rule (the date validators block the save too; this says why).
    // The server applies the same rule and stays the authority.
    const dateProblem = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start', value: raw.startDate, original: this.originalStartDate() },
      { field: 'Planned end',   value: raw.dueDate,   original: this.originalDueDate() },
    ]);
    if (dateProblem) {
      this.form.markAllAsTouched();
      this.toastSvc.error(dateProblem);
      return;
    }
    const actualProblem = this.actualDatesProblem();
    if (actualProblem) {
      this.toastSvc.error(actualProblem);
      return;
    }

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const tagProblem = tagsProblem(this.tags());
    if (tagProblem) {
      this.toastSvc.error(tagProblem);
      return;
    }
    const sourceProblem = actionSourceProblem(this.sourceForm(), this.today(), this.originalSource.date);
    if (sourceProblem) {
      this.toastSvc.error(sourceProblem);
      return;
    }
    const reasonProblem = this.datesRecorded() ? scheduleReasonProblem(this.scheduleReason, false) : null;
    if (reasonProblem) {
      this.toastSvc.error(reasonProblem);
      return;
    }

    this.saving.set(true);

    const payload: ActionItemCreate = {
      title:       raw.title.trim(),
      description: raw.description?.trim() ?? '',
      workspaceId: raw.workspaceId,
      isStandalone: true,
      assigneeIds: raw.assigneeIds,
      priority:    +raw.priority,
      status:      +raw.status,
      startDate:   raw.startDate || null,
      dueDate:     raw.dueDate,
      progress:    +raw.progress,
    };

    const item = this.editItem();
    // An edit never sends isStandalone: it would detach a project item (A-1b).
    const obs$ = item
      ? this.actionSvc.update(item.id, {
          ...toActionItemUpdate(payload),
          ...actualDatesPatch(
            { start: item.actualStartDate, end: item.actualEndDate },
            { start: raw.actualStartDate ?? '', end: raw.actualEndDate ?? '' },
            this.actualEndEditable()),
          tags: tagsPatch(this.originalTags, this.tags()),
          ...actionSourcePatch(this.originalSource, this.sourceForm()),   // F-5: only what changed
          // P-4b: kept with the schedule change after the project's baseline.
          scheduleChangeReason: this.datesRecorded() ? scheduleReasonValue(this.scheduleReason) : undefined,
        })
      : this.actionSvc.create({
          ...payload, tags: this.tags().length ? cleanTags(this.tags()) : undefined, ...actionSourceCreate(this.sourceForm()),
        });

    obs$.subscribe({
      next: () => {
        this.saving.set(false);
        this.toastSvc.success(item ? 'Action item updated.' : 'Action item created.');
        this.router.navigate(['/actions']);
      },
      error: (err) => {
        this.saving.set(false);
        if (err?.status === 422) {
          const msg = (err?.error?.message ?? '').toLowerCase();
          if (msg.includes('date')) {
            this.openDateChangeDialog();
            this.toastSvc.warning('Direct date changes are not allowed for standalone items. Please submit a request.');
          } else if (msg.includes('status')) {
            this.openStatusChangeDialog();
            this.toastSvc.warning('Direct status changes are not allowed for standalone items. Please submit a request.');
          } else {
            this.toastSvc.error(err?.error?.message ?? 'Failed to save action item. Please try again.');
          }
        } else {
          // 400s carry the reason (non-working planned date, refused actual date).
          this.toastSvc.error(err?.error?.message ?? 'Failed to save action item. Please try again.');
        }
      },
    });
  }
}
