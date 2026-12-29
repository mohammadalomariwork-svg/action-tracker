import { Component, OnInit, DestroyRef, inject, signal, computed, HostListener } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import * as XLSX from 'xlsx';

import { MilestoneService } from '../../services/milestone.service';
import { ProjectService } from '../../services/project.service';
import { ActionItemService } from '../../../../core/services/action-item.service';
import { WorkspaceService } from '../../../workspaces/services/workspace.service';
import { ProjectPeopleService } from '../../../../services/project-people.service';
import {
  MilestoneResponse,
  MilestoneStatus,
  MilestoneStatusLabels,
  MilestoneStatusFromApi,
  MilestoneStatusName,
  MilestoneStats,
  MilestoneUpdate,
  ProjectPhase,
  ProjectPhaseLabels,
  NO_PHASE_LABEL,
  toProjectPhase,
  GENERAL_MILESTONE_FLAGS_MESSAGE,
} from '../../models/milestone.models';
import { MilestoneMarksComponent } from '../milestone-marks/milestone-marks.component';
import {
  ActionItem, ActionItemCreate, ActionItemFilter,
  ActionStatus, ActionPriority, AssignableUser, EscalationInfo,
} from '../../../../core/models/action-item.model';
import { PagedResult } from '../../../../core/models/api-response.model';
// PageHeaderComponent removed — using inline wd-merged-header instead
import { BreadcrumbComponent } from '../../../../shared/components/breadcrumb/breadcrumb.component';
import { HasPermissionDirective } from '../../../../shared';
import { CommentsSectionComponent } from '../../../../shared/components/comments-section/comments-section.component';
import { DocumentsSectionComponent } from '../../../../shared/components/documents-section/documents-section.component';
import { WorkingDayHintComponent } from '../../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../../shared/components/working-days/working-days.component';
import { nonWorkingDatesMessage } from '../../../../shared/validators/working-day.validator';
import { isInWorkspaceList } from '../../../../shared/utils/workspace-list-access.util';
import { injectWorkspaceCalendar } from '../../../../services/workspace-calendar.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ActualDatesFieldsComponent } from '../../../../shared/components/actual-dates-fields/actual-dates-fields.component';
import {
  actualDatesPatch, actualDatesProblem, actualEndEditableFor, todayInTimeZone, toDateInput,
} from '../../../../shared/utils/actual-dates.util';
import { ActionStatusOption, withCurrentStatus } from '../../../../shared/utils/action-enum.util';
import { actionDueDateClass } from '../../../../shared/utils/action-due.util';
import { toActionItemUpdate } from '../../../../shared/utils/action-item-payload.util';
import { SubItemCountComponent } from '../../../../shared/components/sub-item-count/sub-item-count.component';
import { TagChipsComponent } from '../../../../shared/components/tag-chips/tag-chips.component';
import { tagsCell } from '../../../../shared/utils/tag-rules.util';
import { ActionSourceFieldsComponent } from '../../../../shared/components/action-source-fields/action-source-fields.component';
import {
  ActionSourceForm, actionSourceCells, actionSourceCreate, actionSourceFormOf, actionSourcePatch, actionSourceProblem,
  emptyActionSourceForm,
} from '../../../../shared/utils/action-source.util';
import { showErrorHere } from '../../../../core/http/server-reason';

import { ScheduleReasonComponent } from '../../../../shared/components/schedule-reason/schedule-reason.component';
import { plannedDatesChanged, scheduleReasonValue } from '../../../../shared/utils/schedule-baseline.util';
import { BaselineVarianceComponent } from '../../../../shared/components/baseline-variance/baseline-variance.component';
@Component({
  selector: 'app-milestone-detail',
  standalone: true,
  imports: [
    SubItemCountComponent, TagChipsComponent,
    CommonModule, FormsModule, RouterLink, BreadcrumbComponent, CommentsSectionComponent, DocumentsSectionComponent,
    WorkingDayHintComponent, WorkingDaysComponent, ActualDatesFieldsComponent, HasPermissionDirective,
    ScheduleReasonComponent, BaselineVarianceComponent, MilestoneMarksComponent, ActionSourceFieldsComponent,
  ],
  templateUrl: './milestone-detail.component.html',
  styleUrl: './milestone-detail.component.scss',
})
export class MilestoneDetailComponent implements OnInit {
  private readonly milestoneService = inject(MilestoneService);
  private readonly projectService = inject(ProjectService);
  private readonly actionService = inject(ActionItemService);
  private readonly workspaceSvc = inject(WorkspaceService);
  private readonly peopleSvc    = inject(ProjectPeopleService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly toastSvc = inject(ToastService);

  projectId!: string;
  milestoneId!: string;
  milestone: MilestoneResponse | null = null;
  isLoading = false;
  errorMessage: string | null = null;
  successMessage: string | null = null;

  // Workspace/Project context (loaded from project)
  workspaceId: string | null = null;
  workspaceTitle: string | null = null;
  /** WO-2026-11 P-2: the project's `canManage` — Edit milestone, Add / Delete action item, comments, files. */
  /** WO-2026-11 P-2b: shown instead of the upload form to non-managers (deleting follows each file's `canDelete`). */
  readonly filesLockedNote = "Only the project's managers can add files to a milestone.";

  canManage = false;
  /**
   * WO-2026-11 P-4 (AM-3): the project's `canManageItems` — Edit milestone and New Action
   * (the manage right on a Draft, Active or On Hold project).
   */
  canManageItems = false;
  /** P-4: why a manager cannot change milestones / items (closed project), from the server. */
  itemsLockedReason: string | null = null;
  /** P-4: the project has left Draft — the milestone's planned dates are frozen. */
  projectDatesFrozen = false;
  /** P-4: the action item being edited has frozen planned dates (its `plannedDatesFrozen`). */
  editingActionDatesFrozen = false;

  // ── Planned dates after the baseline (WO-2026-11 P-4b) ─
  /** The project item being edited (its flags), null for a new item. */
  editingItemRef: ActionItem | null = null;
  /** P-4b: the project has a baseline (milestone date changes are recorded). */
  projectHasBaseline = false;
  /** P-4b: reason kept with a milestone's schedule change. */
  milestoneScheduleReason = '';
  /** Reason kept with the schedule change when a baselined project item's dates change. */
  scheduleReason = '';

  /** P-4b (D10): a worker who cannot change the dates is sent to the action page's request dialog. */
  canRequestItemDates(): boolean {
    const it = this.editingItemRef;
    return !!it?.projectId && this.editingActionDatesFrozen && !!it.canRequestDateChange;
  }

  /** P-4b (rule 6): this edit changes the planned dates of an item whose project has a baseline. */
  itemDatesRecorded(): boolean {
    const it = this.editingItemRef;
    if (!it?.projectId || this.editingActionDatesFrozen || !(it.baselineDueDate || it.addedAfterBaseline)) return false;
    return plannedDatesChanged(
      { start: this.originalActionDates.start, end: this.originalActionDates.due },
      { start: this.actionForm.startDate, end: this.actionForm.dueDate });
  }
  /** WO-2026-11 P-2: the caller sees the workspace only through a project role (no link; calendar through the project). */
  viaProjectRole = false;
  /** WO-2026-16 SW-2b: the workspace is in the caller's list — only then is it a link. */
  inWorkspaceList = true;

  // Working calendar of the project's workspace (WO-2026-11 C-3)
  private readonly calendarWorkspaceId = signal<string | null>(null);
  private readonly calendarViaProject = signal<string | null>(null);
  readonly calendar = injectWorkspaceCalendar(() => this.calendarWorkspaceId(), () => this.calendarViaProject());
  /** Dates the edited record holds now; unchanged dates are never flagged (Q8). */
  originalActionDates: { start: string | null; due: string | null } = { start: null, due: null };
  originalMilestoneDates: { start: string | null; due: string | null } = { start: null, due: null };
  // Actual dates of the edited action item (WO-2026-11 A-1)
  /** Today in the workspace calendar's time zone: the latest day an actual date may be. */
  readonly today = computed(() => todayInTimeZone(this.calendar()?.calendar.timeZoneId));
  editingActionStandalone = false;
  /** Source, reference and source date in the drawer (WO-2026-12 F-5); on edit sent only when they changed. */
  actionSource: ActionSourceForm = emptyActionSourceForm();
  originalActionSource: ActionSourceForm = emptyActionSourceForm();
  private originalActionActual: { start: string | null; end: string | null } = { start: null, end: null };
  projectName: string | null = null;

  // Stats
  milestoneStats: MilestoneStats | null = null;

  readonly MilestoneStatus = MilestoneStatus;
  readonly MilestoneStatusLabels = MilestoneStatusLabels;

  // ── Action Items ─────────────────────────────────────────
  actionItems: ActionItem[] = [];
  actionTotalCount = 0;
  actionPageNumber = 1;
  actionPageSize = 10;
  actionLoading = false;
  allUsers: AssignableUser[] = [];

  // Drawer form
  showActionForm = false;
  editingActionId: string | null = null;
  actionSaving = false;
  actionForm: ActionItemFormData = this.emptyActionForm();
  assigneeDropdownOpen = false;
  assigneeSearchTerm = '';
  editingEscalations: EscalationInfo[] = [];

  // Milestone edit drawer
  showEditMilestoneForm = false;
  milestoneSaving = false;
  milestoneEditForm: MilestoneEditFormData = this.emptyMilestoneEditForm();

  readonly MILESTONE_STATUS_OPTIONS = [
    { value: MilestoneStatus.NotStarted, label: 'Not Started' },
    { value: MilestoneStatus.InProgress, label: 'In Progress' },
    { value: MilestoneStatus.Completed,  label: 'Completed'   },
    { value: MilestoneStatus.Delayed,    label: 'Delayed'     },
    { value: MilestoneStatus.Cancelled,  label: 'Cancelled'   },
  ];

  compareNumeric(a: any, b: any): boolean {
    return +a === +b;
  }

  /** Null-aware, so "No phase" (null) never matches a number (`+null` is 0). WO-2026-11 P-4. */
  comparePhase(a: unknown, b: unknown): boolean {
    return a == null || b == null ? a == null && b == null : +a === +b;
  }

  // Delete
  deletingActionId: string | null = null;

  // Show deleted toggle
  showDeleted = false;

  // Expose enums to template
  readonly ActionStatus = ActionStatus;
  readonly ActionPriority = ActionPriority;

  readonly STATUS_OPTIONS = [
    { value: ActionStatus.ToDo,       label: 'To Do'       },
    { value: ActionStatus.InProgress, label: 'In Progress' },
    { value: ActionStatus.InReview,   label: 'In Review'   },
    { value: ActionStatus.Done,       label: 'Done'        },
    { value: ActionStatus.Overdue,    label: 'Overdue'     },
  ];

  readonly PRIORITY_OPTIONS = [
    { value: ActionPriority.Low,      label: 'Low'      },
    { value: ActionPriority.Medium,   label: 'Medium'   },
    { value: ActionPriority.High,     label: 'High'     },
    { value: ActionPriority.Critical, label: 'Critical' },
  ];

  /** The edit form's statuses: a Deferred or Cancelled item keeps its own. */
  get editStatusOptions(): ActionStatusOption[] {
    return withCurrentStatus(this.STATUS_OPTIONS, this.editingItemRef?.statusCode);
  }

  get actionTotalPages(): number {
    return Math.ceil(this.actionTotalCount / this.actionPageSize) || 1;
  }

  ngOnInit(): void {
    this.projectId = this.route.snapshot.paramMap.get('projectId')!;
    this.milestoneId = this.route.snapshot.paramMap.get('milestoneId')!;
    this.loadMilestone();
    this.loadProject();
    this.loadStats();
  }

  private loadMilestone(): void {
    this.isLoading = true;
    this.errorMessage = null;

    this.milestoneService.getById(this.projectId, this.milestoneId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.milestone = res.data ?? null;
          this.isLoading = false;
        },
        error: (err) => {
          this.errorMessage = showErrorHere(err) ?? 'Failed to load milestone details.';
          this.isLoading = false;
        },
      });
  }

  private loadProject(): void {
    this.projectService.getById(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.workspaceId = res.data?.workspaceId ?? null;
          this.canManage = !!res.data?.canManage;
          this.canManageItems = !!res.data?.canManageItems;                        // WO-2026-11 P-4
          this.itemsLockedReason = this.canManage ? res.data?.itemsLockedReason ?? null : null;
          this.projectDatesFrozen = !!res.data?.plannedDatesFrozen;   // per caller since WO-2026-11 P-4b
          this.projectHasBaseline = !!res.data?.hasBaseline;
          this.viaProjectRole = res.data?.canOpenWorkspace === false;
          this.inWorkspaceList = isInWorkspaceList(res.data);
          this.calendarViaProject.set(this.projectId);
          this.calendarWorkspaceId.set(this.workspaceId);
          this.workspaceTitle = res.data?.workspaceTitle ?? null;
          this.projectName = res.data?.name ?? null;
          this.loadActionItems();
          this.loadAssignableUsers();
        },
        error: () => {},
      });
  }

  /**
   * Assignees of this milestone's action items (WO-2026-11 P-2): the
   * workspace's assignable users plus the project's team — or only the
   * project's people for a caller who reaches it through a project role (D4).
   */
  private loadAssignableUsers(): void {
    this.peopleSvc.assignableUsers(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => this.allUsers = res.data ?? [],
        error: (err) => { showErrorHere(err); this.allUsers = []; },
      });
  }

  get breadcrumbItems(): { label: string; route?: string }[] {
    return [
      !this.inWorkspaceList ? { label: 'My Projects', route: '/projects/my' } : { label: 'Workspaces', route: '/workspaces' },
      !this.inWorkspaceList
        ? { label: this.workspaceTitle ?? '…' }
        : { label: this.workspaceTitle ?? '…', route: '/workspaces/' + (this.workspaceId ?? '') },
      { label: this.projectName ?? '…', route: '/projects/' + this.projectId },
      { label: this.milestone?.name ?? 'Loading…' },
    ];
  }

  private loadStats(): void {
    this.milestoneService.getMilestoneStats(this.projectId, this.milestoneId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => this.milestoneStats = res.data ?? null,
        error: () => {},
      });
  }

  // ── Action Items ────────────────────────────────────────
  loadActionItems(): void {
    if (!this.workspaceId) return;
    this.actionLoading = true;
    const filter: ActionItemFilter = {
      milestoneId:    this.milestoneId,
      pageNumber:     this.actionPageNumber,
      pageSize:       this.actionPageSize,
      sortBy:         'dueDate',
      sortDescending: false,
      includeDeleted: this.showDeleted || undefined,
    };

    this.actionService.getAll(filter)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          const paged: PagedResult<ActionItem> = res.data;
          this.actionItems = paged.items;
          this.actionTotalCount = paged.totalCount;
          this.actionLoading = false;
        },
        error: () => {
          this.actionLoading = false;
        },
      });
  }

  actionPrevPage(): void {
    if (this.actionPageNumber > 1) {
      this.actionPageNumber--;
      this.loadActionItems();
    }
  }

  actionNextPage(): void {
    if (this.actionPageNumber < this.actionTotalPages) {
      this.actionPageNumber++;
      this.loadActionItems();
    }
  }

  toggleShowDeleted(): void {
    this.showDeleted = !this.showDeleted;
    this.actionPageNumber = 1;
    this.loadActionItems();
  }

  // ── Action Item Form ────────────────────────────────────
  private emptyActionForm(): ActionItemFormData {
    return {
      title: '',
      description: '',
      assigneeIds: [],
      priority: ActionPriority.Medium,
      status: ActionStatus.ToDo,
      startDate: '',
      dueDate: '',
      actualStartDate: '',
      actualEndDate: '',
      progress: 0,
      isEscalated: false,
      escalationExplanation: '',
    };
  }

  onStatusChange(): void {
    if (+this.actionForm.status === ActionStatus.Done) {
      this.actionForm.progress = 100;
    }
  }

  /** True when this save can set the actual end (editing, moving to Done directly). */
  actualEndEditable(): boolean {
    return !!this.editingActionId && actualEndEditableFor(this.actionForm.status, this.editingActionStandalone);
  }

  openNewActionForm(): void {
    this.editingActionId = null;
    this.editingActionDatesFrozen = false;   // a new item's dates are set freely (P-4)
    this.editingItemRef = null;
    this.actionForm = this.emptyActionForm();
    this.originalActionDates = { start: null, due: null };
    this.actionSource = emptyActionSourceForm();
    this.originalActionSource = emptyActionSourceForm();
    this.editingEscalations = [];
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
    this.showActionForm = true;
  }

  openEditActionForm(item: ActionItem): void {
    this.editingActionId = item.id;
    this.editingActionDatesFrozen = !!item.plannedDatesFrozen;   // WO-2026-11 P-4, per caller since P-4b
    this.editingItemRef = item;
    this.scheduleReason = '';
    this.actionForm = {
      title:       item.title,
      description: item.description,
      assigneeIds: item.assignees.map(a => a.userId),
      priority:    item.priorityCode,
      status:      item.statusCode,
      startDate:   item.startDate ? item.startDate.slice(0, 10) : '',
      dueDate:     item.dueDate.slice(0, 10),
      actualStartDate: toDateInput(item.actualStartDate),
      actualEndDate:   toDateInput(item.actualEndDate),
      progress:    item.progress,
      isEscalated: false,
      escalationExplanation: '',
    };
    this.originalActionDates = { start: this.actionForm.startDate || null, due: this.actionForm.dueDate || null };
    this.originalActionActual = { start: item.actualStartDate, end: item.actualEndDate };
    this.editingActionStandalone = item.isStandalone;
    this.originalActionSource = actionSourceFormOf(item);
    this.actionSource = { ...this.originalActionSource };
    this.editingEscalations = item.escalations ?? [];
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
    this.showActionForm = true;
  }

  cancelActionForm(): void {
    this.showActionForm = false;
    this.editingActionId = null;
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
  }

  @HostListener('document:click')
  onDocumentClick(): void {
    this.assigneeDropdownOpen = false;
  }

  get filteredUsers(): AssignableUser[] {
    if (!this.assigneeSearchTerm.trim()) return this.allUsers;
    const term = this.assigneeSearchTerm.toLowerCase();
    return this.allUsers.filter(u => u.userName.toLowerCase().includes(term));
  }

  getAssigneeName(userId: string): string {
    return this.allUsers.find(u => u.userId === userId)?.userName ?? userId;
  }

  toggleAssignee(userId: string): void {
    const idx = this.actionForm.assigneeIds.indexOf(userId);
    if (idx >= 0) {
      this.actionForm.assigneeIds.splice(idx, 1);
    } else {
      this.actionForm.assigneeIds.push(userId);
    }
  }

  isAssigneeSelected(userId: string): boolean {
    return this.actionForm.assigneeIds.includes(userId);
  }

  saveAction(): void {
    if (!this.actionForm.title.trim() || this.actionForm.assigneeIds.length === 0 || !this.actionForm.dueDate || !this.workspaceId) {
      return;
    }
    if (this.actionForm.isEscalated && !this.actionForm.escalationExplanation?.trim()) {
      return;
    }

    // Working-day rule — the server applies the same check and stays the authority.
    const dateProblem = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start', value: this.actionForm.startDate, original: this.originalActionDates.start },
      { field: 'Planned end',   value: this.actionForm.dueDate,   original: this.originalActionDates.due },
    ]);
    if (dateProblem) {
      this.toastSvc.error(dateProblem);
      return;
    }
    const endAllowed = this.actualEndEditable();
    const actualProblem = this.editingActionId ? actualDatesProblem({
      start: this.actionForm.actualStartDate,
      end: endAllowed ? this.actionForm.actualEndDate : '',
      doneAfterSave: endAllowed,
      today: this.today(),
    }) : null;
    if (actualProblem) {
      this.toastSvc.error(actualProblem);
      return;
    }
    const sourceProblem = actionSourceProblem(this.actionSource, this.today(), this.originalActionSource.date);
    if (sourceProblem) {
      this.toastSvc.error(sourceProblem);
      return;
    }

    this.actionSaving = true;
    const payload: ActionItemCreate = {
      title:       this.actionForm.title.trim(),
      description: this.actionForm.description?.trim() ?? '',
      workspaceId: this.workspaceId,
      projectId:   this.projectId,
      milestoneId: this.milestoneId,
      isStandalone: false,
      assigneeIds: this.actionForm.assigneeIds,
      priority:    +this.actionForm.priority as ActionPriority,
      status:      +this.actionForm.status as ActionStatus,
      startDate:   this.actionForm.startDate || null,
      dueDate:     this.actionForm.dueDate,
      progress:    +this.actionForm.progress,
      isEscalated: !!this.actionForm.isEscalated,
      escalationExplanation: this.actionForm.isEscalated ? this.actionForm.escalationExplanation?.trim() : undefined,
    };

    // An edit never sends isStandalone; the flag follows the project link (A-1b).
    const obs$ = this.editingActionId
      ? this.actionService.update(this.editingActionId, {
          ...toActionItemUpdate(payload),
          ...actualDatesPatch(this.originalActionActual,
            { start: this.actionForm.actualStartDate, end: this.actionForm.actualEndDate }, endAllowed),
          ...actionSourcePatch(this.originalActionSource, this.actionSource),   // F-5: only what changed
          scheduleChangeReason: this.itemDatesRecorded() ? scheduleReasonValue(this.scheduleReason) : undefined,   // P-4b
        })
      : this.actionService.create({ ...payload, ...actionSourceCreate(this.actionSource) });

    obs$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.actionSaving = false;
        this.showActionForm = false;
        this.editingActionId = null;
        this.successMessage = this.editingActionId ? 'Action item updated.' : 'Action item created.';
        this.loadActionItems();
      },
      error: (err) => {
        this.actionSaving = false;
        this.errorMessage = err?.error?.message ?? 'Failed to save action item.';
      },
    });
  }

  deleteAction(item: ActionItem): void {
    if (!confirm(`Delete action "${item.title}"?`)) return;
    this.deletingActionId = item.id;

    this.actionService.delete(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.deletingActionId = null;
          this.successMessage = `Action "${item.actionId}" deleted.`;
          this.loadActionItems();
        },
        error: (err) => {
          this.deletingActionId = null;
          this.errorMessage = showErrorHere(err) ?? 'Failed to delete action item.';
        },
      });
  }

  // ── Milestone Edit Form ────────────────────────────────
  readonly ProjectPhase = ProjectPhase;
  readonly ProjectPhaseLabels = ProjectPhaseLabels;
  readonly NO_PHASE_LABEL = NO_PHASE_LABEL;
  /** WO-2026-12 F-1: shown under the disabled switches of the General milestone. */
  readonly GENERAL_MILESTONE_FLAGS_MESSAGE = GENERAL_MILESTONE_FLAGS_MESSAGE;
  readonly PHASE_OPTIONS = [
    ProjectPhase.Initiation,
    ProjectPhase.Planning,
    ProjectPhase.Execution,
    ProjectPhase.MonitoringAndControlling,
    ProjectPhase.Closing,
  ];

  private emptyMilestoneEditForm(): MilestoneEditFormData {
    return {
      name: '',
      description: '',
      sequenceOrder: 1,
      phase: null,
      plannedStartDate: '',
      plannedDueDate: '',
      actualCompletionDate: '',
      isDeadlineFixed: false,
      status: MilestoneStatus.NotStarted,
      completionPercentage: 0,
      approverUserId: '',
      isGate: false,
      isKeyMilestone: false,
    };
  }

  openEditMilestoneForm(): void {
    if (!this.milestone) return;
    this.milestoneEditForm = {
      name: this.milestone.name,
      description: this.milestone.description ?? '',
      sequenceOrder: this.milestone.sequenceOrder,
      // P-4: a milestone without a phase stays without one (before, it became Initiation).
      phase: toProjectPhase(this.milestone.phase),
      plannedStartDate: this.milestone.plannedStartDate?.slice(0, 10) ?? '',
      plannedDueDate: this.milestone.plannedDueDate?.slice(0, 10) ?? '',
      actualCompletionDate: this.milestone.actualCompletionDate?.slice(0, 10) ?? '',
      isDeadlineFixed: this.milestone.isDeadlineFixed,
      status: MilestoneStatusFromApi[this.milestone.status],
      completionPercentage: this.milestone.completionPercentage,
      approverUserId: this.milestone.approverUserId ?? '',
      isGate: !!this.milestone.isGate,                   // WO-2026-12 F-1
      isKeyMilestone: !!this.milestone.isKeyMilestone,
    };
    this.originalMilestoneDates = {
      start: this.milestoneEditForm.plannedStartDate || null,
      due:   this.milestoneEditForm.plannedDueDate || null,
    };
    this.milestoneScheduleReason = '';
    this.showEditMilestoneForm = true;
  }

  /** P-4b: the project has a baseline and this milestone edit changes its planned dates (recorded). */
  milestoneDatesRecorded(): boolean {
    return this.projectHasBaseline && !this.projectDatesFrozen && plannedDatesChanged(
      { start: this.originalMilestoneDates.start, end: this.originalMilestoneDates.due },
      { start: this.milestoneEditForm.plannedStartDate, end: this.milestoneEditForm.plannedDueDate });
  }

  cancelEditMilestoneForm(): void {
    this.showEditMilestoneForm = false;
  }

  saveEditMilestone(): void {
    if (!this.milestoneEditForm.name.trim() || !this.milestoneEditForm.plannedStartDate || !this.milestoneEditForm.plannedDueDate) {
      return;
    }

    // Working-day rule on the planned dates only (the actual completion date is not checked).
    const dateProblem = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start date', value: this.milestoneEditForm.plannedStartDate, original: this.originalMilestoneDates.start },
      { field: 'Planned due date',   value: this.milestoneEditForm.plannedDueDate,   original: this.originalMilestoneDates.due },
    ]);
    if (dateProblem) {
      this.toastSvc.error(dateProblem);
      return;
    }

    this.milestoneSaving = true;

    const payload: MilestoneUpdate = {
      name: this.milestoneEditForm.name.trim(),
      description: this.milestoneEditForm.description?.trim() || undefined,
      sequenceOrder: +this.milestoneEditForm.sequenceOrder,
      // P-4: null = no phase (before, `+null` sent 0).
      phase: this.milestoneEditForm.phase == null ? null : +this.milestoneEditForm.phase as ProjectPhase,
      plannedStartDate: this.milestoneEditForm.plannedStartDate,
      plannedDueDate: this.milestoneEditForm.plannedDueDate,
      actualCompletionDate: this.milestoneEditForm.actualCompletionDate || undefined,
      isDeadlineFixed: !!this.milestoneEditForm.isDeadlineFixed,
      status: +this.milestoneEditForm.status as MilestoneStatus,
      completionPercentage: +this.milestoneEditForm.completionPercentage,
      approverUserId: this.milestoneEditForm.approverUserId || undefined,
      scheduleChangeReason: this.milestoneDatesRecorded() ? scheduleReasonValue(this.milestoneScheduleReason) : undefined,   // P-4b
      isGate: !!this.milestoneEditForm.isGate,                   // WO-2026-12 F-1
      isKeyMilestone: !!this.milestoneEditForm.isKeyMilestone,
    };

    this.milestoneService.update(this.projectId, this.milestoneId, payload)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.milestoneSaving = false;
          this.showEditMilestoneForm = false;
          this.milestone = res.data ?? this.milestone;
          this.successMessage = 'Milestone updated successfully.';
          this.loadStats();
        },
        error: (err) => {
          this.milestoneSaving = false;
          this.errorMessage = err?.error?.message ?? 'Failed to update milestone.';
        },
      });
  }

  // ── Export ─────────────────────────────────────────────
  exportToExcel(): void {
    const ms = this.milestone;
    if (!ms) return;

    const wb = XLSX.utils.book_new();

    // Sheet 1: Milestone Info
    const infoRows: Record<string, unknown>[] = [
      { Field: 'Code',                   Value: ms.milestoneCode },
      { Field: 'Name',                   Value: ms.name },
      { Field: 'Project',                Value: this.projectName ?? '' },
      { Field: 'Workspace',              Value: this.workspaceTitle ?? '' },
      { Field: 'Status',                 Value: ms.statusLabel },
      { Field: 'Sequence Order',         Value: ms.sequenceOrder },
      { Field: 'Completion %',           Value: `${ms.completionPercentage}%` },
      { Field: 'Planned Start',          Value: ms.plannedStartDate          ? new Date(ms.plannedStartDate).toLocaleDateString()          : '' },
      { Field: 'Planned Due',            Value: ms.plannedDueDate            ? new Date(ms.plannedDueDate).toLocaleDateString()            : '' },
      { Field: 'Actual Completion',      Value: ms.actualCompletionDate      ? new Date(ms.actualCompletionDate).toLocaleDateString()      : '' },
      { Field: 'Baseline Start',         Value: ms.baselinePlannedStartDate  ? new Date(ms.baselinePlannedStartDate).toLocaleDateString()  : '' },
      { Field: 'Baseline Due',           Value: ms.baselinePlannedDueDate    ? new Date(ms.baselinePlannedDueDate).toLocaleDateString()    : '' },
      { Field: 'Schedule Variance',      Value: ms.scheduleVarianceDays != null ? this.varianceLabel(ms.scheduleVarianceDays) : '' },
      { Field: 'Description',            Value: ms.description ?? '' },
      { Field: 'Created',                Value: ms.createdAt  ? new Date(ms.createdAt).toLocaleDateString()  : '' },
      { Field: 'Last Updated',           Value: ms.updatedAt  ? new Date(ms.updatedAt).toLocaleDateString()  : '' },
    ];
    if (this.milestoneStats) {
      infoRows.push(
        { Field: 'Total Action Items',   Value: this.milestoneStats.totalActionItems },
        { Field: 'Completion Rate',      Value: `${this.milestoneStats.completionRate}%` },
        { Field: 'On-Time Delivery',     Value: `${this.milestoneStats.onTimeDeliveryRate}%` },
        { Field: 'Escalated Actions',    Value: this.milestoneStats.escalatedActionItems },
      );
    }
    XLSX.utils.book_append_sheet(wb, XLSX.utils.json_to_sheet(infoRows), 'Milestone Info');

    // Sheet 2: Action Items
    const actionRows = this.actionItems.map(a => ({
      'ID':         a.actionId,
      'Title':      a.title,
      'Assignees':  a.assignees.map(x => x.fullName).join(', '),
      'Status':     a.statusLabel,
      'Priority':   a.priorityLabel,
      'Planned Start': a.startDate ? new Date(a.startDate).toLocaleDateString() : '',
      'Planned End':   new Date(a.dueDate).toLocaleDateString(),
      'Actual Start':  a.actualStartDate ? new Date(a.actualStartDate).toLocaleDateString() : '',
      'Actual End':    a.actualEndDate ? new Date(a.actualEndDate).toLocaleDateString() : '',
      'Progress':   `${a.progress}%`,
      'Escalated':  a.isEscalated ? 'Yes' : 'No',
      'Tags':       tagsCell(a.tags),
      'Source':     actionSourceCells(a)[0],             // WO-2026-12 F-5
      'Source Reference': actionSourceCells(a)[1],
    }));
    XLSX.utils.book_append_sheet(wb, XLSX.utils.json_to_sheet(actionRows.length ? actionRows : [{}]), 'Action Items');

    const filename = `milestone-${ms.milestoneCode}-${new Date().toISOString().slice(0, 10)}.xlsx`;
    XLSX.writeFile(wb, filename);
  }

  printToPDF(): void {
    window.print();
  }

  // ── Milestone helpers ──────────────────────────────────
  milestoneStatusClass(s: MilestoneStatusName): string {
    switch (s) {
      case 'notStarted': return 'badge bg-secondary';
      case 'inProgress': return 'badge bg-primary';
      case 'completed':  return 'badge bg-success';
      case 'delayed':    return 'badge bg-warning text-dark';
      case 'cancelled':  return 'badge bg-danger';
    }
  }

  varianceClass(days: number | null | undefined): string {
    if (days == null) return '';
    if (days > 0) return 'text-danger';
    if (days < 0) return 'text-success';
    return '';
  }

  varianceLabel(days: number | null | undefined): string {
    if (days == null) return '';
    if (days === 0) return 'On schedule';
    if (days > 0) return `${days} day${days > 1 ? 's' : ''} behind`;
    const abs = Math.abs(days);
    return `${abs} day${abs > 1 ? 's' : ''} ahead`;
  }

  // ── Action item helpers ────────────────────────────────
  assigneeNames(item: ActionItem): string {
    return item.assignees?.map(a => a.fullName).join(', ') || '—';
  }

  assigneeInitial(item: ActionItem): string {
    return item.assignees?.[0]?.fullName?.charAt(0)?.toUpperCase() || '?';
  }

  priorityClass(p: ActionPriority): string {
    switch (+p) {
      case ActionPriority.Critical: return 'badge bg-danger';
      case ActionPriority.High:     return 'badge bg-warning text-dark';
      case ActionPriority.Medium:   return 'badge bg-info text-dark';
      case ActionPriority.Low:      return 'badge bg-secondary';
      default:                      return 'badge bg-light text-dark';
    }
  }

  statusClass(s: ActionStatus): string {
    switch (+s) {
      case ActionStatus.ToDo:       return 'badge bg-secondary';
      case ActionStatus.InProgress: return 'badge bg-primary';
      case ActionStatus.InReview:   return 'badge bg-warning text-dark';
      case ActionStatus.Done:       return 'badge bg-success';
      case ActionStatus.Overdue:    return 'badge bg-danger';
      default:                      return 'badge bg-light text-dark';
    }
  }

  /** Done items are never marked (shared/utils/action-due.util.ts). */
  dueDateClass(item: ActionItem): string {
    return actionDueDateClass(item);
  }
}

interface ActionItemFormData {
  title: string;
  description: string;
  assigneeIds: string[];
  priority: ActionPriority;
  status: ActionStatus;
  startDate: string;
  dueDate: string;
  actualStartDate: string;
  actualEndDate: string;
  progress: number;
  isEscalated: boolean;
  escalationExplanation: string;
}

interface MilestoneEditFormData {
  name: string;
  description: string;
  sequenceOrder: number;
  phase: ProjectPhase | null;   // WO-2026-11 P-4: optional
  plannedStartDate: string;
  plannedDueDate: string;
  actualCompletionDate: string;
  isDeadlineFixed: boolean;
  status: MilestoneStatus;
  completionPercentage: number;
  approverUserId: string;
  isGate: boolean;           // WO-2026-12 F-1
  isKeyMilestone: boolean;
}
