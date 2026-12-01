import { Component, OnInit, DestroyRef, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { forkJoin } from 'rxjs';
import * as XLSX from 'xlsx';

import { ProjectService } from '../../services/project.service';
import { MilestoneService } from '../../services/milestone.service';
import { ActionItemService } from '../../../../core/services/action-item.service';
import { WorkspaceService } from '../../../workspaces/services/workspace.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ProjectWorkflowService } from '../../../../services/project-workflow.service';
import { AuthService } from '../../../../core/services/auth.service';
import {
  ProjectResponse, ProjectUpdate, ProjectStats,
  ProjectType, ProjectStatus, ProjectPriority,
  StrategicObjectiveOption,
} from '../../models/project.models';
import { ProjectApprovalRequest } from '../../models/project-approval.models';
import { MilestoneResponse } from '../../models/milestone.models';
import {
  ActionItem, ActionItemFilter, ActionStatus, AssignableUser,
} from '../../../../core/models/action-item.model';
import { PagedResult } from '../../../../core/models/api-response.model';
import { BreadcrumbComponent } from '../../../../shared/components/breadcrumb/breadcrumb.component';
import { CommentsSectionComponent } from '../../../../shared/components/comments-section/comments-section.component';
import { DocumentsSectionComponent } from '../../../../shared/components/documents-section/documents-section.component';
import { MilestoneSectionComponent } from '../milestone-section/milestone-section.component';
import { ProjectDateConflictsComponent } from '../project-date-conflicts/project-date-conflicts.component';
import { RiskRegisterSectionComponent } from '../../risk-register-section/risk-register-section.component';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import { WorkingDayHintComponent } from '../../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../../shared/components/working-days/working-days.component';
import { nonWorkingDatesMessage } from '../../../../shared/validators/working-day.validator';
import { injectWorkspaceCalendar } from '../../../../services/workspace-calendar.service';
import { varianceLabel } from '../../../../shared/utils/actual-dates.util';
import {
  CurrentProjectClassification, ProjectClassificationSelectComponent,
} from '../../../../shared/components/project-classification-select/project-classification-select.component';
import { internalClassificationPatch } from '../../../../shared/utils/project-classification-rules.util';
import { showErrorHere } from '../../../../core/http/server-reason';
import {
  editableStatusOptions, leadPmOptions, LeadPmOption, ProjectStatusOption, statusEditHint,
} from '../../../../shared/utils/project-edit-options.util';
import { ProjectPeoplePanelComponent } from '../project-people-panel/project-people-panel.component';
import { ProjectPeopleFieldsComponent } from '../../../../shared/components/project-people-fields/project-people-fields.component';
import { ProjectPeopleService } from '../../../../services/project-people.service';
import { PersonOption, ProjectPeopleValue } from '../../../../models/project-people.model';
import {
  emptyPeopleValue, peoplePatch, peopleValueFrom, userListOptions,
} from '../../../../shared/utils/project-people.util';

interface EditFormData {
  name: string;
  description: string;
  projectType: ProjectType;
  /** Internal classification (WO-2026-11 P-1); null = none. */
  internalClassificationId: string | null;
  strategicObjectiveId: string | null;
  priority: ProjectPriority;
  projectManagerUserId: string;
  plannedStartDate: string;
  plannedEndDate: string;
  approvedBudget: number | null;
  status: ProjectStatus;
  actualStartDate: string;
}

import { ScheduleReasonComponent } from '../../../../shared/components/schedule-reason/schedule-reason.component';
import { BaselineVarianceComponent } from '../../../../shared/components/baseline-variance/baseline-variance.component';
import { ProjectScheduleChangesComponent } from '../project-schedule-changes/project-schedule-changes.component';
import { plannedDatesChanged, reasonRequiredForProjectEnd, scheduleReasonProblem, scheduleReasonValue } from '../../../../shared/utils/schedule-baseline.util';

@Component({
  selector: 'app-project-detail',
  standalone: true,
  imports: [
    CommonModule, RouterLink, FormsModule,
    CommentsSectionComponent, DocumentsSectionComponent,
    MilestoneSectionComponent, RiskRegisterSectionComponent, BreadcrumbComponent, HasPermissionDirective,
    WorkingDayHintComponent, WorkingDaysComponent, ProjectClassificationSelectComponent,
    ProjectPeoplePanelComponent, ProjectPeopleFieldsComponent, ProjectDateConflictsComponent,
    ScheduleReasonComponent, BaselineVarianceComponent, ProjectScheduleChangesComponent,
  ],
  templateUrl: './project-detail.component.html',
  styleUrl: './project-detail.component.scss',
})
export class ProjectDetailComponent implements OnInit {
  private readonly projectService     = inject(ProjectService);
  private readonly milestoneService   = inject(MilestoneService);
  private readonly actionService      = inject(ActionItemService);
  private readonly workspaceSvc       = inject(WorkspaceService);
  private readonly workflowService    = inject(ProjectWorkflowService);
  private readonly authService        = inject(AuthService);
  private readonly route              = inject(ActivatedRoute);
  private readonly destroyRef         = inject(DestroyRef);
  private readonly toastSvc           = inject(ToastService);
  private readonly peopleSvc          = inject(ProjectPeopleService);

  projectId!: string;
  project: ProjectResponse | null = null;

  // Working calendar of the project's workspace (WO-2026-11 C-3)
  private readonly calendarWorkspaceId = signal<string | null>(null);
  /** Set when the caller sees the workspace only through a project role (D6). */
  private readonly calendarViaProject = signal<string | null>(null);
  readonly calendar = injectWorkspaceCalendar(() => this.calendarWorkspaceId(), () => this.calendarViaProject());
  stats: ProjectStats | null = null;
  isLoading = false;
  errorMessage: string | null = null;

  // ── Gantt ───────────────────────────────────────────────
  showGantt      = false;
  ganttLoading   = false;
  ganttLoaded    = false;
  ganttMilestones: MilestoneResponse[] = [];
  ganttActions:    ActionItem[]        = [];

  // Gantt tooltip
  ganttTooltip: {
    type: 'project' | 'milestone' | 'action';
    title: string;
    status: string;
    startDate: string | null;
    endDate: string | null;
    progress?: number;
    priority?: string;
    assignees?: string[];
    /** Action items only (WO-2026-11 A-1). */
    actualStartDate?: string | null;
    /** Action items only (WO-2026-11 A-2): sub-items, shown as "x of y done". */
    subItemCount?: number;
    subItemDoneCount?: number;
    actualEndDate?: string | null;
    varianceDays?: number | null;
    x: number;
    y: number;
  } | null = null;

  readonly ProjectType = ProjectType;
  readonly ProjectStatus = ProjectStatus;
  readonly ProjectPriority = ProjectPriority;

  // ── Edit form state ──────────────────────────────────
  showEditForm    = false;
  saving          = false;
  saveEditError: string | null = null;
  allUsers: AssignableUser[] = [];
  strategicObjectives: StrategicObjectiveOption[] = [];
  strategicObjectivesLoaded = false;
  editForm: EditFormData = this.emptyEditForm();

  // ── People block of the edit drawer (WO-2026-11 P-2) ──
  editPeople: ProjectPeopleValue = emptyPeopleValue();
  /** What the project had when the drawer opened; null = could not load (lists are then left alone). */
  private originalPeople: ProjectPeopleValue | null = null;
  peopleLoading = false;
  canAddProjectManagers = false;
  workspacePmOptions: PersonOption[] | null = null;
  editTriedSave = false;

  // ── Approval workflow ──────────────────────────────
  approvalRequests: ProjectApprovalRequest[] = [];
  canReview = false;
  currentUserId = '';
  showApprovalHistory = true;
  showSubmitModal = false;
  submitReason = '';

  /** WO-2026-11 P-4: bumped after a milestone / item save so the date-conflicts banner reloads. */
  dateConflictsToken = 0;
  submittingApproval = false;
  submitError: string | null = null;
  submitValidationErrors: string[] = [];
  validatingSubmit = false;
  showReviewModal = false;
  reviewIsApproval = true;
  reviewComment = '';
  reviewingApproval = false;
  pendingRequestId: string | null = null;

  readonly PROJECT_PRIORITY_OPTIONS = [
    { value: ProjectPriority.Low,      label: 'Low'      },
    { value: ProjectPriority.Medium,   label: 'Medium'   },
    { value: ProjectPriority.High,     label: 'High'     },
    { value: ProjectPriority.Critical, label: 'Critical' },
  ];

  /** WO-2026-11 P-2b (fix 1): only the statuses a plain edit may set (the response's `allowedStatuses`). */
  editStatusOptions: ProjectStatusOption[] = [];
  editStatusHint: string | null = null;
  /** WO-2026-11 P-2b (fix 6): the workspace's Project Managers list, plus a current lead who is not on it. */
  leadPmChoices: LeadPmOption[] = [];

  ngOnInit(): void {
    this.projectId = this.route.snapshot.paramMap.get('id')!;
    this.loadProject();
    this.loadStats();
    this.loadApprovalRequests();
    this.loadCanReview();
    this.authService.currentUser$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(u => {
      if (u) this.currentUserId = u.userId;
    });
  }

  // ── Data loading ───────────────────────────────────────
  private loadProject(): void {
    this.isLoading = true;
    this.errorMessage = null;

    this.projectService.getById(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.project = res.data ?? null;
          this.calendarWorkspaceId.set(this.project?.workspaceId ?? null);
          this.calendarViaProject.set(this.project && !this.project.canOpenWorkspace ? this.project.id : null);
          this.isLoading = false;
          // The workspace's lists answer 404 to callers who reach the project only
          // through a project role (WO-2026-11 P-2), so they are not asked for.
          if (this.project?.workspaceId && this.project.canOpenWorkspace && this.project.canManage) {
            this.loadUsers(this.project.workspaceId);
          }
        },
        error: (err) => {
          this.errorMessage = showErrorHere(err) ?? 'Failed to load project details.';
          this.isLoading = false;
        },
      });
  }

  loadStats(): void {
    this.projectService.getStats(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => { this.stats = res.data ?? null; },
        error: () => {},
      });
  }

  private loadUsers(workspaceId: string): void {
    this.workspaceSvc.getAssignableUsers(workspaceId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => { this.allUsers = res.data ?? []; },
        error: () => { this.allUsers = []; },
      });
  }

  // ── Approval workflow methods ──────────────────────────
  loadApprovalRequests(): void {
    this.workflowService.getApprovalRequestsForProject(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => {
          if (res.success) this.approvalRequests = res.data;
        },
        error: () => {},
      });
  }

  private loadCanReview(): void {
    this.workflowService.canReviewProject(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => {
          if (res.success) this.canReview = res.data.canReview;
        },
        error: () => {},
      });
  }

  /**
   * A Draft project and the server's `canSubmit`: its lead or additional PMs (P-2, D3)
   * and the Admin role (WO-2026-11 P-2b, B5).
   */
  get canSubmitForApproval(): boolean {
    return !!this.project
      && this.project.status === ProjectStatus.Draft
      && this.project.canSubmit === true;
  }

  /** Authors keep their own comments; through a project role only, the P-2 ceiling (a manager) applies. */
  get canEditOwnComments(): boolean {
    return this.canOpenWorkspace || this.canManage;
  }

  /** Edit, Add and the People panel's changes follow the project's `canManage` (P-2). */
  /** WO-2026-11 P-2b: shown instead of the upload form to non-managers (deleting follows each file's `canDelete`). */
  readonly filesLockedNote = "Only the project's managers can add files to the project.";

  get canManage(): boolean {
    return !!this.project?.canManage;
  }

  /** False for a caller who reaches the project only through a project role: the workspace is not a link. */
  get canOpenWorkspace(): boolean {
    return this.project?.canOpenWorkspace !== false;
  }

  get breadcrumbItems(): { label: string; route?: string }[] {
    const prj = this.project;
    const items: { label: string; route?: string }[] = [];
    if (this.canOpenWorkspace) {
      items.push({ label: 'Workspaces', route: '/workspaces' });
      items.push({ label: prj?.workspaceTitle ?? '…', route: '/workspaces/' + (prj?.workspaceId ?? '') });
    } else {
      items.push({ label: 'My Projects', route: '/projects/my' });
      items.push({ label: prj?.workspaceTitle ?? '…' });
    }
    items.push({ label: prj?.name ?? 'Loading…' });
    return items;
  }

  /** After a change on the People panel: sponsors and roles are shown from the project. */
  onPeopleChanged(): void {
    this.projectService.getById(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => { if (res.data) this.project = res.data; },
        error: err => { showErrorHere(err); },
      });
  }

  get isPendingApproval(): boolean {
    return !!this.project && this.project.status === ProjectStatus.PendingApproval;
  }

  /** Not Draft (submitted or later). P-4b: the Edit button follows `canManageItems` instead. */
  get isProjectFrozen(): boolean {
    return !!this.project && this.project.status !== ProjectStatus.Draft;
  }

  openSubmitModal(): void {
    this.submitValidationErrors = [];
    this.validatingSubmit = true;
    this.workflowService.validateSubmit(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => {
          this.validatingSubmit = false;
          if (res.success && res.data.isValid) {
            this.submitReason = '';
            this.submitError = null;
            this.showSubmitModal = true;
          } else {
            this.submitValidationErrors = res.data?.errors ?? ['Validation failed.'];
          }
        },
        error: () => {
          this.validatingSubmit = false;
          this.submitValidationErrors = ['Failed to validate project. Please try again.'];
        },
      });
  }

  submitForApproval(): void {
    if (!this.submitReason.trim()) return;
    this.submittingApproval = true;
    this.workflowService.submitForApproval({
      projectId: this.projectId,
      reason: this.submitReason.trim(),
    }).subscribe({
      next: () => {
        this.toastSvc.success('Project submitted for approval');
        this.showSubmitModal = false;
        this.submittingApproval = false;
        this.loadProject();
        this.loadApprovalRequests();
      },
      error: (err) => {
        this.submitError = showErrorHere(err) ?? err?.error?.detail ?? err?.message ?? 'Failed to submit for approval';
        this.submittingApproval = false;
      },
    });
  }

  openReviewModal(isApproval: boolean): void {
    this.reviewIsApproval = isApproval;
    this.reviewComment = '';
    this.pendingRequestId = this.approvalRequests.find(r => r.status === 'Pending')?.id ?? null;
    this.showReviewModal = true;
  }

  reviewApproval(): void {
    if (!this.pendingRequestId) return;
    if (!this.reviewIsApproval && !this.reviewComment.trim()) return;
    this.reviewingApproval = true;
    this.workflowService.reviewApprovalRequest(this.pendingRequestId, {
      requestId: this.pendingRequestId,
      isApproved: this.reviewIsApproval,
      reviewComment: this.reviewComment.trim() || null,
    }).subscribe({
      next: () => {
        const action = this.reviewIsApproval ? 'approved' : 'rejected';
        this.toastSvc.success(`Project ${action} successfully`);
        this.showReviewModal = false;
        this.reviewingApproval = false;
        this.loadProject();
        this.loadApprovalRequests();
        this.loadStats();
      },
      error: (err) => {
        this.toastSvc.error(err?.error?.message ?? 'Failed to review approval');
        this.reviewingApproval = false;
      },
    });
  }

  approvalStatusClass(status: string): string {
    switch (status) {
      case 'Pending':  return 'badge bg-warning text-dark';
      case 'Approved': return 'badge bg-success';
      case 'Rejected': return 'badge bg-danger';
      default:         return 'badge bg-secondary';
    }
  }

  // ── Edit form ──────────────────────────────────────────
  private emptyEditForm(): EditFormData {
    return {
      name: '', description: '',
      projectType: ProjectType.Operational,
      internalClassificationId: null,
      strategicObjectiveId: null,
      priority: ProjectPriority.Medium,
      projectManagerUserId: '',
      plannedStartDate: '', plannedEndDate: '',
      approvedBudget: null,
      status: ProjectStatus.Draft,
      actualStartDate: '',
    };
  }

  /** The edited project's internal classification, for the dropdown (shows an inactive one too). */
  get currentClassification(): CurrentProjectClassification | null {
    const prj = this.project;
    return prj?.internalClassificationId
      ? { id: prj.internalClassificationId, name: prj.internalClassificationName, isActive: prj.internalClassificationIsActive }
      : null;
  }

  openEditForm(): void {
    const prj = this.project;
    if (!prj) return;

    this.editForm = {
      name: prj.name,
      description: prj.description ?? '',
      projectType: prj.projectType,
      internalClassificationId: prj.internalClassificationId ?? null,
      strategicObjectiveId: prj.strategicObjectiveId ?? null,
      priority: prj.priority,
      projectManagerUserId: prj.projectManagerUserId,
      plannedStartDate: prj.plannedStartDate ? String(prj.plannedStartDate).substring(0, 10) : '',
      plannedEndDate: prj.plannedEndDate ? String(prj.plannedEndDate).substring(0, 10) : '',
      approvedBudget: prj.approvedBudget ?? null,
      status: prj.status,
      actualStartDate: prj.actualStartDate ? String(prj.actualStartDate).substring(0, 10) : '',
    };
    this.editStatusOptions = editableStatusOptions(prj.status, prj.allowedStatuses);
    this.editStatusHint = statusEditHint(prj.status);
    this.refreshLeadPmChoices();

    this.editTriedSave = false;
    this.editScheduleReason = '';
    this.saveEditError = null;
    this.loadEditPeople(prj);

    if (prj.projectType === ProjectType.Strategic) {
      this.loadStrategicObjectives();
    } else {
      this.strategicObjectives = [];
      this.strategicObjectivesLoaded = false;
    }

    this.showEditForm = true;
  }

  /** The people block: everyone on the project now, and the PM list for additional PMs (D4). */
  private loadEditPeople(prj: ProjectResponse): void {
    this.editPeople = emptyPeopleValue(prj.sponsors.map(s => ({ userId: s.userId, fullName: s.fullName, email: s.email })));
    this.originalPeople = null;
    this.canAddProjectManagers = false;
    this.peopleLoading = true;
    this.peopleSvc.get(prj.id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        if (res.data) {
          this.editPeople = peopleValueFrom(res.data);
          this.originalPeople = peopleValueFrom(res.data);
          this.canAddProjectManagers = res.data.canAddProjectManagers;
        }
        this.peopleLoading = false;
      },
      error: err => {
        this.saveEditError = showErrorHere(err) ?? "Could not load the project's people; they are left as they are.";
        this.peopleLoading = false;
      },
    });
    if (prj.canOpenWorkspace && this.workspacePmOptions === null) {
      this.workspaceSvc.getProjectManagers(prj.workspaceId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: res => { this.workspacePmOptions = userListOptions(res.data); this.refreshLeadPmChoices(); },
        error: err => { showErrorHere(err); this.workspacePmOptions = []; this.refreshLeadPmChoices(); },
      });
    }
  }

  private refreshLeadPmChoices(): void {
    this.leadPmChoices = leadPmOptions(this.workspacePmOptions, this.project?.projectManagerUserId, this.project?.projectManagerName);
  }

  /** Planned dates the project holds now; unchanged dates are never flagged (Q8). */
  get originalPlannedStart(): string | null {
    return this.project?.plannedStartDate ? String(this.project.plannedStartDate).substring(0, 10) : null;
  }

  get originalPlannedEnd(): string | null {
    return this.project?.plannedEndDate ? String(this.project.plannedEndDate).substring(0, 10) : null;
  }

  cancelEditForm(): void {
    this.showEditForm = false;
    this.saveEditError = null;
  }

  onProjectTypeChange(): void {
    if (this.editForm.projectType === ProjectType.Strategic) {
      this.loadStrategicObjectives();
    } else {
      this.editForm.strategicObjectiveId = null;
      this.strategicObjectives = [];
      this.strategicObjectivesLoaded = false;
    }
  }

  private loadStrategicObjectives(): void {
    if (!this.project) return;
    // A project-only caller cannot read the workspace's plan (404): the
    // project's own objective is kept as it is (WO-2026-11 P-2).
    if (!this.project.canOpenWorkspace) {
      this.strategicObjectives = this.project.strategicObjectiveId
        ? [{ id: this.project.strategicObjectiveId, statement: this.project.strategicObjectiveStatement ?? 'Current objective', objectiveCode: '' }]
        : [];
      this.strategicObjectivesLoaded = true;
      return;
    }
    this.projectService.getStrategicObjectivesForWorkspace(this.project.workspaceId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.strategicObjectives = res.data ?? [];
          this.strategicObjectivesLoaded = true;
        },
        error: () => {
          this.strategicObjectives = [];
          this.strategicObjectivesLoaded = true;
        },
      });
  }

  get isProjectStrategic(): boolean {
    return this.editForm.projectType === ProjectType.Strategic;
  }

  get hasDateRangeError(): boolean {
    return !!(this.editForm.plannedStartDate && this.editForm.plannedEndDate
      && this.editForm.plannedEndDate <= this.editForm.plannedStartDate);
  }

  // ── Planned dates after the baseline (WO-2026-11 P-4b) ──
  /** Reason kept with the schedule change. */
  editScheduleReason = '';

  /** The project has a baseline and this edit changes its planned dates: the change is recorded. */
  editDatesRecorded(): boolean {
    const prj = this.project;
    return !!prj?.hasBaseline && plannedDatesChanged(
      { start: prj.plannedStartDate, end: prj.plannedEndDate },
      { start: this.editForm.plannedStartDate, end: this.editForm.plannedEndDate });
  }

  /** D3: a later planned end after the baseline needs a reason (client copy of the server rule). */
  editReasonRequired(): boolean {
    return reasonRequiredForProjectEnd(this.project?.hasBaseline, this.project?.plannedEndDate, this.editForm.plannedEndDate);
  }

  saveEdit(): void {
    this.editTriedSave = true;
    if (!this.editForm.name.trim() || !this.editForm.projectManagerUserId
      || this.editPeople.sponsors.length === 0 || this.peopleLoading
      || !this.editForm.plannedStartDate || !this.editForm.plannedEndDate
      || this.hasDateRangeError) {
      return;
    }
    if (this.isProjectStrategic && !this.editForm.strategicObjectiveId) {
      return;
    }
    // WO-2026-11 P-4b (D3): after the baseline, a later planned end needs a reason (the field says so).
    if (this.editDatesRecorded() && scheduleReasonProblem(this.editScheduleReason, this.editReasonRequired())) {
      return;
    }

    // Working-day rule on the planned dates — the server applies the same check.
    const dateProblem = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start date', value: this.editForm.plannedStartDate, original: this.originalPlannedStart },
      { field: 'Planned end date',   value: this.editForm.plannedEndDate,   original: this.originalPlannedEnd },
    ]);
    if (dateProblem) {
      this.saveEditError = dateProblem;
      return;
    }

    this.saveEditError = null;

    // Validate milestone/action-item structure when transitioning to Active or Completed
    const needsValidation =
      (this.editForm.status === ProjectStatus.Active   && this.project?.status !== ProjectStatus.Active) ||
      (this.editForm.status === ProjectStatus.Completed && this.project?.status !== ProjectStatus.Completed);

    if (needsValidation) {
      this.saving = true;
      this.validateMilestoneStructure(this.editForm.status, () => this.doSaveEdit());
      return;
    }

    this.doSaveEdit();
  }

  private validateMilestoneStructure(targetStatus: ProjectStatus, onValid: () => void): void {
    const actionFilter: ActionItemFilter = {
      projectId:      this.projectId,
      pageNumber:     1,
      pageSize:       500,
      sortBy:         'dueDate',
      sortDescending: false,
    };

    // WO-2026-11 P-4 (AM-1, D4): no minimum number of milestones and no "every
    // milestone has an action item" check any more — the server dropped both.
    forkJoin({
      actions:    this.actionService.getAll(actionFilter),
    })
    .pipe(takeUntilDestroyed(this.destroyRef))
    .subscribe({
      next: ({ actions }) => {
        const actionList = (actions.data as PagedResult<ActionItem>).items ?? [];

        // When completing, all action items must be Done or Cancelled
        if (targetStatus === ProjectStatus.Completed) {
          const doneStatuses: (string | number)[] = [
            ActionStatus.Done, ActionStatus.Cancelled,
            'done', 'cancelled',
          ];
          const incompleteActions = actionList.filter(a =>
            !doneStatuses.includes(a.status as string | number)
          );

          if (incompleteActions.length > 0) {
            const names = incompleteActions.map(a => `"${a.title}"`).join(', ');
            this.saveEditError =
              `Cannot complete the project: all action items must be Done or Cancelled. ` +
              `Incomplete action items: ${names}.`;
            this.saving = false;
            return;
          }
        }

        onValid();
      },
      error: () => {
        this.saveEditError = 'Could not validate milestones. Please try again.';
        this.saving = false;
      },
    });
  }

  private doSaveEdit(): void {
    this.saving = true;

    const payload: ProjectUpdate = {
      name:                   this.editForm.name.trim(),
      description:            this.editForm.description?.trim() || undefined,
      projectType:            this.editForm.projectType,
      ...internalClassificationPatch(this.project?.internalClassificationId, this.editForm.internalClassificationId),
      status:                 this.editForm.status,
      strategicObjectiveId:   this.editForm.strategicObjectiveId || undefined,
      priority:               this.editForm.priority,
      projectManagerUserId:   this.editForm.projectManagerUserId,
      ...peoplePatch(this.originalPeople, this.editPeople),
      plannedStartDate:       this.editForm.plannedStartDate,
      plannedEndDate:         this.editForm.plannedEndDate,
      actualStartDate:        this.editForm.actualStartDate || undefined,
      approvedBudget:         this.editForm.approvedBudget ? +this.editForm.approvedBudget : undefined,
      scheduleChangeReason:   this.editDatesRecorded() ? scheduleReasonValue(this.editScheduleReason) : undefined,   // P-4b
    };

    this.projectService.update(this.projectId, payload)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.saving = false;
          this.showEditForm = false;
          this.saveEditError = null;
          this.toastSvc.success('Project updated.');
          this.loadProject();
          this.loadStats();
        },
        error: (err) => {
          this.saving = false;
          this.saveEditError = showErrorHere(err) ?? err?.error?.detail ?? 'Failed to update project.';
        },
      });
  }

  // ── Gantt ───────────────────────────────────────────────
  toggleGantt(): void {
    this.showGantt = !this.showGantt;
    if (this.showGantt && !this.ganttLoaded) {
      this.loadGanttData();
    }
  }

  private loadGanttData(): void {
    this.ganttLoading = true;
    const actionFilter: ActionItemFilter = {
      projectId: this.projectId,
      pageNumber: 1,
      pageSize: 500,
      sortBy: 'dueDate',
      sortDescending: false,
    };
    forkJoin({
      milestones: this.milestoneService.getByProject(this.projectId),
      actions:    this.actionService.getAll(actionFilter),
    })
    .pipe(takeUntilDestroyed(this.destroyRef))
    .subscribe({
      next: ({ milestones, actions }) => {
        this.ganttMilestones = (milestones.data ?? [])
          .sort((a, b) => a.sequenceOrder - b.sequenceOrder);
        this.ganttActions = (actions.data as PagedResult<ActionItem>).items ?? [];
        this.ganttLoaded  = true;
        this.ganttLoading = false;
      },
      error: () => { this.ganttLoading = false; },
    });
  }

  get ganttRange(): { start: Date; end: Date; totalMs: number } {
    const prj = this.project!;
    let start = new Date(prj.plannedStartDate);
    let end   = new Date(prj.plannedEndDate);

    for (const ms of this.ganttMilestones) {
      if (ms.plannedStartDate) { const d = new Date(ms.plannedStartDate); if (d < start) start = d; }
      if (ms.plannedDueDate)   { const d = new Date(ms.plannedDueDate);   if (d > end)   end   = d; }
    }
    for (const a of this.ganttActions) {
      if (a.startDate) { const d = new Date(a.startDate); if (d < start) start = d; }
      if (a.dueDate)   { const d = new Date(a.dueDate);   if (d > end)   end   = d; }
    }
    // 5-day padding on each side
    start = new Date(start.getTime() - 5 * 86_400_000);
    end   = new Date(end.getTime()   + 5 * 86_400_000);
    return { start, end, totalMs: end.getTime() - start.getTime() };
  }

  ganttBarStyle(startStr: string | null, endStr: string | null): Record<string, string> {
    if (!endStr) return { display: 'none' };
    const { start, totalMs } = this.ganttRange;
    const s = startStr ? new Date(startStr) : new Date(endStr);
    const e = new Date(endStr);
    const leftMs  = Math.max(0, s.getTime() - start.getTime());
    const widthMs = Math.max(86_400_000, e.getTime() - s.getTime()); // min 1 day
    return {
      left:  `${(leftMs  / totalMs * 100).toFixed(2)}%`,
      width: `${(widthMs / totalMs * 100).toFixed(2)}%`,
    };
  }

  get ganttMonths(): { label: string; left: number; width: number }[] {
    const { start, end, totalMs } = this.ganttRange;
    const months: { label: string; left: number; width: number }[] = [];
    const cur = new Date(start.getFullYear(), start.getMonth(), 1);
    while (cur <= end) {
      const mStart = new Date(cur);
      const mEnd   = new Date(cur.getFullYear(), cur.getMonth() + 1, 1);
      const left   = Math.max(0,   (mStart.getTime() - start.getTime()) / totalMs * 100);
      const right  = Math.min(100, (mEnd.getTime()   - start.getTime()) / totalMs * 100);
      if (right > left) {
        months.push({
          label: mStart.toLocaleDateString('en-US', { month: 'short', year: '2-digit' }),
          left,
          width: right - left,
        });
      }
      cur.setMonth(cur.getMonth() + 1);
    }
    return months;
  }

  get todayLeft(): number {
    const { start, totalMs } = this.ganttRange;
    return Math.max(0, Math.min(100,
      (Date.now() - start.getTime()) / totalMs * 100
    ));
  }

  ganttActionsForMilestone(milestoneId: string): ActionItem[] {
    return this.ganttActions.filter(a => a.milestoneId === milestoneId);
  }

  get ganttStandaloneActions(): ActionItem[] {
    return this.ganttActions.filter(a => !a.milestoneId);
  }

  ganttActionBarClass(item: ActionItem): string {
    const STATUS_MAP: Record<string, ActionStatus> = {
      todo: ActionStatus.ToDo, inprogress: ActionStatus.InProgress,
      inreview: ActionStatus.InReview, done: ActionStatus.Done,
      overdue: ActionStatus.Overdue,
    };
    const st = typeof item.status === 'number'
      ? item.status
      : STATUS_MAP[String(item.status).toLowerCase()] ?? ActionStatus.ToDo;
    switch (st) {
      case ActionStatus.Done:       return 'gantt-bar--done';
      case ActionStatus.Overdue:    return 'gantt-bar--overdue';
      case ActionStatus.InProgress: return 'gantt-bar--inprogress';
      case ActionStatus.InReview:   return 'gantt-bar--inreview';
      default:                      return 'gantt-bar--todo';
    }
  }

  showGanttTooltip(
    event: MouseEvent,
    type: 'project' | 'milestone' | 'action',
    title: string,
    status: string,
    startDate: string | null,
    endDate: string | null,
    extra?: {
      progress?: number; priority?: string; assignees?: string[];
      actualStartDate?: string | null; actualEndDate?: string | null; varianceDays?: number | null;
    },
  ): void {
    this.ganttTooltip = { type, title, status, startDate, endDate, ...extra, ...this.tooltipPos(event) };
  }

  moveGanttTooltip(event: MouseEvent): void {
    if (this.ganttTooltip) {
      Object.assign(this.ganttTooltip, this.tooltipPos(event));
    }
  }

  hideGanttTooltip(): void {
    this.ganttTooltip = null;
  }

  /** Tooltip details of an action bar: assignees plus its actual dates (WO-2026-11 A-1). */
  actionTooltipExtra(action: ActionItem) {
    return {
      progress: action.progress,
      priority: action.priorityLabel,
      assignees: this.actionAssigneeNames(action),
      actualStartDate: action.actualStartDate,
      actualEndDate: action.actualEndDate,
      varianceDays: action.actualEndVarianceDays,
      subItemCount: action.subItemCount,
      subItemDoneCount: action.subItemDoneCount,
    };
  }

  readonly varianceLabel = varianceLabel;

  actionAssigneeNames(action: ActionItem): string[] {
    return action.assignees.map(a => a.fullName);
  }

  private tooltipPos(event: MouseEvent): { x: number; y: number } {
    const offset = 14;
    const tw = 280; // approx tooltip width
    const th = 200; // approx tooltip height
    const x = (event.clientX + offset + tw > window.innerWidth)
      ? event.clientX - tw - offset
      : event.clientX + offset;
    const y = (event.clientY + offset + th > window.innerHeight)
      ? event.clientY - th - offset
      : event.clientY + offset;
    return { x, y };
  }

  // ── Export ─────────────────────────────────────────────
  exportToExcel(): void {
    const prj = this.project;
    if (!prj) return;

    const wb = XLSX.utils.book_new();

    // Sheet 1: Project Info
    const infoRows: Record<string, unknown>[] = [
      { Field: 'Code',                    Value: prj.projectCode },
      { Field: 'Name',                    Value: prj.name },
      { Field: 'Workspace',               Value: prj.workspaceTitle },
      { Field: 'Type',                    Value: prj.projectTypeLabel },
      { Field: 'Internal classification', Value: prj.internalClassificationName ?? '' },
      { Field: 'Status',                  Value: prj.statusLabel },
      { Field: 'Priority',                Value: prj.priorityLabel },
      { Field: 'Manager',                 Value: prj.projectManagerName },
      { Field: 'Sponsors',                Value: prj.sponsors.map(s => s.fullName).join(', ') },
      { Field: 'Org Unit',                Value: prj.ownerOrgUnitName ?? '' },
      { Field: 'Planned Start',           Value: prj.plannedStartDate  ? new Date(prj.plannedStartDate).toLocaleDateString()  : '' },
      { Field: 'Planned End',             Value: prj.plannedEndDate    ? new Date(prj.plannedEndDate).toLocaleDateString()    : '' },
      { Field: 'Actual Start',            Value: prj.actualStartDate   ? new Date(prj.actualStartDate).toLocaleDateString()   : '' },
      { Field: 'Approved Budget',         Value: prj.approvedBudget != null ? `${prj.approvedBudget} ${prj.currency}` : '' },
      { Field: 'Baselined',               Value: prj.isBaselined ? 'Yes' : 'No' },
      { Field: 'Strategic Objective',     Value: prj.strategicObjectiveStatement ?? '' },
      { Field: 'Description',             Value: prj.description ?? '' },
      { Field: 'Created',                 Value: prj.createdAt ? new Date(prj.createdAt).toLocaleDateString() : '' },
      { Field: 'Last Updated',            Value: prj.updatedAt ? new Date(prj.updatedAt).toLocaleDateString() : '' },
    ];
    if (this.stats) {
      infoRows.push(
        { Field: 'Milestones',      Value: this.stats.milestoneCount },
        { Field: 'Action Items',    Value: this.stats.actionItemCount },
        { Field: 'Completion Rate', Value: `${this.stats.completionRate}%` },
        { Field: 'On-Time Rate',    Value: `${this.stats.onTimeRate}%` },
        { Field: 'Escalated',       Value: this.stats.escalatedCount },
      );
    }
    XLSX.utils.book_append_sheet(wb, XLSX.utils.json_to_sheet(infoRows), 'Project Info');

    const filename = `project-${prj.projectCode}-${new Date().toISOString().slice(0, 10)}.xlsx`;
    XLSX.writeFile(wb, filename);
  }

  printToPDF(): void {
    window.print();
  }

  // ── Display helpers ────────────────────────────────────
  priorityClass(p: ProjectPriority): string {
    switch (p) {
      case ProjectPriority.Critical: return 'badge bg-danger';
      case ProjectPriority.High:     return 'badge bg-warning text-dark';
      case ProjectPriority.Medium:   return 'badge bg-info text-dark';
      case ProjectPriority.Low:      return 'badge bg-secondary';
      default:                       return 'badge bg-light text-dark';
    }
  }

  statusClass(s: ProjectStatus): string {
    switch (s) {
      case ProjectStatus.Draft:     return 'badge bg-secondary';
      case ProjectStatus.Active:    return 'badge bg-primary';
      case ProjectStatus.OnHold:    return 'badge bg-warning text-dark';
      case ProjectStatus.Completed: return 'badge bg-success';
      case ProjectStatus.Cancelled:       return 'badge bg-danger';
      case ProjectStatus.PendingApproval: return 'badge bg-warning text-dark';
      default:                            return 'badge bg-light text-dark';
    }
  }

  typeClass(t: ProjectType): string {
    switch (t) {
      case ProjectType.Strategic:   return 'badge bg-primary';
      case ProjectType.Operational: return 'badge bg-info text-dark';
      default:                      return 'badge bg-light text-dark';
    }
  }
}
