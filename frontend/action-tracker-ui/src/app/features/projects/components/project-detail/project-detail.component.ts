import { Component, OnInit, DestroyRef, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import * as XLSX from 'xlsx';

import { ProjectService } from '../../services/project.service';
import { ActionItemService } from '../../../../core/services/action-item.service';
import { WorkspaceService } from '../../../workspaces/services/workspace.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ProjectWorkflowService } from '../../../../services/project-workflow.service';
import { ProjectRiskService } from '../../../../services/project-risk.service';
import { ProjectRiskStats } from '../../../../models/project-risk.model';
import { AuthService } from '../../../../core/services/auth.service';
import {
  ProjectResponse, ProjectUpdate, ProjectStats,
  ProjectType, ProjectStatus, ProjectPriority,
} from '../../models/project.models';
import { ProjectApprovalRequest } from '../../models/project-approval.models';
import {
  ActionStatus, AssignableUser,
} from '../../../../core/models/action-item.model';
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
import {
  PROJECT_ACTUAL_END_HINT, PROJECT_ACTUAL_END_LOCKED_HINT, projectActualEndPatch, projectActualEndProblem, toDay,
} from '../../../../shared/utils/project-actual-dates.util';
import { todayInTimeZone } from '../../../../shared/utils/actual-dates.util';
import { injectWorkspaceCalendar } from '../../../../services/workspace-calendar.service';
import {
  CurrentProjectClassification, ProjectClassificationSelectComponent,
} from '../../../../shared/components/project-classification-select/project-classification-select.component';
import { internalClassificationPatch } from '../../../../shared/utils/project-classification-rules.util';
import {
  CurrentOwnerOrgUnit, OwnerOrgUnitSelectComponent,
} from '../../../../shared/components/owner-org-unit-select/owner-org-unit-select.component';
import {
  CurrentStrategicObjective, StrategicObjectiveSelectComponent, currentObjectiveOf,
} from '../../../../shared/components/strategic-objective-select/strategic-objective-select.component';
import { ownerOrgUnitPatch } from '../../../../shared/utils/owner-org-unit.util';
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
  /** Owning org unit (WO-2026-12 F-6); null = none. */
  ownerOrgUnitId: string | null;
  strategicObjectiveId: string | null;
  priority: ProjectPriority;
  projectManagerUserId: string;
  plannedStartDate: string;
  plannedEndDate: string;
  approvedBudget: number | null;
  status: ProjectStatus;
  actualStartDate: string;
  /** 2026-12-08: only on Completed; '' = keep (the server sets today on the move into Completed). */
  actualEndDate: string;
}

import { ScheduleReasonComponent } from '../../../../shared/components/schedule-reason/schedule-reason.component';
import { BaselineVarianceComponent } from '../../../../shared/components/baseline-variance/baseline-variance.component';
import { ProjectScheduleChangesComponent } from '../project-schedule-changes/project-schedule-changes.component';
import { plannedDatesChanged, reasonRequiredForProjectEnd, scheduleReasonProblem, scheduleReasonValue } from '../../../../shared/utils/schedule-baseline.util';
import { ProjectGanttComponent } from '../project-gantt/project-gantt.component';
import { ProjectStatusUpdatesComponent } from '../project-status-updates/project-status-updates.component';
import { ProjectDecisionsComponent } from '../project-decisions/project-decisions.component';
import { ProjectDependenciesComponent } from '../project-dependencies/project-dependencies.component';
import { ProjectMeetingsComponent } from '../project-meetings/project-meetings.component';
import { ProjectMeetingService } from '../../../../services/project-meeting.service';
import { EmailOriginComponent } from '../../../../shared/components/email-origin/email-origin.component';
import { ProjectDecisionService } from '../../../../services/project-decision.service';
import { ProjectDecisionStats } from '../../../../models/project-decision.model';
import { ProjectStatusUpdateState } from '../../../../models/project-status-update.model';
import { daysAgoLabel } from '../../../../shared/utils/project-status-update-rules.util';
import { loadAllActionItems, missingCount } from '../../../../shared/utils/load-all-pages.util';
import {
  DEFAULT_PROJECT_VIEW, ProjectView, parseProjectView, readStoredProjectView, resolveProjectView, storeProjectView,
} from '../../../../shared/utils/project-view.util';

@Component({
  selector: 'app-project-detail',
  standalone: true,
  imports: [
    CommonModule, RouterLink, FormsModule,
    CommentsSectionComponent, DocumentsSectionComponent, EmailOriginComponent,
    MilestoneSectionComponent, RiskRegisterSectionComponent, BreadcrumbComponent, HasPermissionDirective,
    WorkingDayHintComponent, WorkingDaysComponent, ProjectClassificationSelectComponent, OwnerOrgUnitSelectComponent,
    StrategicObjectiveSelectComponent, ProjectPeoplePanelComponent, ProjectPeopleFieldsComponent, ProjectDateConflictsComponent,
    ScheduleReasonComponent, BaselineVarianceComponent, ProjectScheduleChangesComponent,
    ProjectGanttComponent, ProjectStatusUpdatesComponent, ProjectDecisionsComponent, ProjectDependenciesComponent,
    ProjectMeetingsComponent,
  ],
  templateUrl: './project-detail.component.html',
  styleUrl: './project-detail.component.scss',
})
export class ProjectDetailComponent implements OnInit {
  private readonly projectService     = inject(ProjectService);
  private readonly actionService      = inject(ActionItemService);
  private readonly workspaceSvc       = inject(WorkspaceService);
  private readonly workflowService    = inject(ProjectWorkflowService);
  private readonly authService        = inject(AuthService);
  private readonly route              = inject(ActivatedRoute);
  private readonly router             = inject(Router);
  private readonly destroyRef         = inject(DestroyRef);
  private readonly toastSvc           = inject(ToastService);
  private readonly peopleSvc          = inject(ProjectPeopleService);
  private readonly riskService        = inject(ProjectRiskService);
  private readonly decisionService    = inject(ProjectDecisionService);
  private readonly meetingService     = inject(ProjectMeetingService);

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

  // ── View: Gantt (default), List (WO-2026-11 P-3) or Risks (P-5) ─────
  /** `?view=` wins, then the last choice in this browser, then the Gantt. */
  readonly view = signal<ProjectView>(resolveProjectView(null, readStoredProjectView()));

  /**
   * WO-2026-11 P-5: the project's risk stats — one `GET /projects/:id/risks/stats` per page load
   * (the call the risk section used to make itself), shown as the open count on the Risks tab and
   * passed to the section. Null while loading or after a failed load (the tab then has no number).
   */
  readonly riskStats = signal<ProjectRiskStats | null>(null);
  /** The Risks tab's number: `openRisks` — the same figure as the register's "Open" card. */
  readonly openRiskCount = computed(() => this.riskStats()?.openRisks ?? null);
  /**
   * WO-2026-12 F-3: the project's decision counts — one `GET /projects/:id/decisions/stats` per page
   * load and after a change in the Decisions view; the tab shows `pending`, the view its cards.
   */
  readonly decisionStats = signal<ProjectDecisionStats | null>(null);

  /**
   * 2026-12-08: the project's own comments and files are read-only (status updates and decisions
   * took their place). The Details view lists them only when there are any — the counts the two
   * read-only sections report after loading.
   */
  readonly earlierComments = signal(0);
  readonly earlierFiles    = signal(0);
  readonly hasEarlier      = computed(() => this.earlierComments() > 0 || this.earlierFiles() > 0);
  readonly pendingDecisionCount = computed(() => this.decisionStats()?.pending ?? null);

  /**
   * WO-2026-14 MM-4: the Meetings view. AI document parsing on or off (`GET /api/document-ai/status`,
   * once per page load; null until it answers or when it could not be read); while it is off the
   * page asks once whether the project has meetings. The view is offered while the feature is on
   * or the project has meetings — with the feature off and no meetings the page looks as before.
   */
  readonly meetingImportEnabled = signal<boolean | null>(null);
  /** The project's meetings (from the page's probe, then from the view); null = not known. */
  readonly meetingCount = signal<number | null>(null);
  readonly meetingsOffered = computed(() =>
    this.meetingImportEnabled() === true || (this.meetingCount() ?? 0) > 0 || this.view() === 'meetings');
  /** The import notification's `?meeting=`: the row the view brings into sight. */
  readonly focusMeetingId = signal<string | null>(null);
  /** The view came from `?view=` (a link), not from the stored choice. */
  private viewFromAddress = false;

  /** WO-2026-12 F-2: the stale rule's day count, from the Status updates view once it has loaded (default 14). */
  staleAfterDays = 14;

  readonly ProjectType = ProjectType;
  readonly ProjectStatus = ProjectStatus;
  readonly ProjectPriority = ProjectPriority;

  // ── Edit form state ──────────────────────────────────
  showEditForm    = false;
  saving          = false;
  saveEditError: string | null = null;
  allUsers: AssignableUser[] = [];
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
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      this.viewFromAddress = parseProjectView(params.get('view')) !== null;
      this.view.set(resolveProjectView(params.get('view'), readStoredProjectView()));
      this.focusMeetingId.set(params.get('meeting'));
      this.leaveMeetingsIfNotOffered();
    });
    this.loadProject();
    this.loadStats();
    this.loadRiskStats();
    this.loadDecisionStats();
    this.loadMeetingState();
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

  /** WO-2026-11 P-5: on load and after a risk is added, changed or deleted in the Risks view. */
  loadRiskStats(): void {
    this.riskService.getRiskStats(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => this.riskStats.set(res.success ? res.data ?? null : null),
        error: () => this.riskStats.set(null),
      });
  }

  /** WO-2026-12 F-3: on load and after a decision is raised, changed, decided, withdrawn, deleted or restored. */
  loadDecisionStats(): void {
    this.decisionService.stats(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => this.decisionStats.set(res.success ? res.data ?? null : null),
        error: () => this.decisionStats.set(null),
      });
  }

  /**
   * WO-2026-14 MM-4: whether importing minutes is on; when it is off, whether the project has
   * meetings. A failure of either counts as "off" / "none" and is not toasted — the view is then
   * simply not offered (opened through a link, it shows its own failure).
   */
  private loadMeetingState(): void {
    this.meetingService.featureStatus()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => {
          const on = !!res.data?.enabled;
          this.meetingImportEnabled.set(on);
          if (on) return;
          this.loadMeetingCount();
        },
        error: err => {
          showErrorHere(err);
          this.meetingImportEnabled.set(false);
          this.loadMeetingCount();
        },
      });
  }

  private loadMeetingCount(): void {
    this.meetingService.list(this.projectId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: res => {
          this.meetingCount.update(n => n ?? (res.data?.items?.length ?? 0));
          this.leaveMeetingsIfNotOffered();
        },
        error: err => {
          showErrorHere(err);
          this.meetingCount.update(n => n ?? 0);
          this.leaveMeetingsIfNotOffered();
        },
      });
  }

  /** The view reports its meetings after each load or change. */
  onMeetingCount(count: number): void {
    this.meetingCount.set(count);
  }

  /**
   * A stored choice of Meetings on a project where it is not offered (feature off, no meetings)
   * opens the Gantt instead — without changing the stored choice. A link (`?view=meetings`) is kept.
   */
  private leaveMeetingsIfNotOffered(): void {
    if (this.view() !== 'meetings' || this.viewFromAddress) return;
    if (this.meetingImportEnabled() === false && this.meetingCount() === 0) this.view.set(DEFAULT_PROJECT_VIEW);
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

  /** Edit, Add and the People panel's changes follow the project's `canManage` (P-2). */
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

  /** Today in the workspace calendar's time zone — the last day an actual end may take (2026-12-08). */
  readonly editToday = computed(() => todayInTimeZone(this.calendar()?.calendar.timeZoneId));

  /** The edit drawer's actual end follows the chosen status: only a Completed project has one. */
  get editActualEndEnabled(): boolean {
    return this.editForm.status === ProjectStatus.Completed;
  }

  /** A status other than Completed takes the typed actual end away (the field is disabled then). */
  onEditStatusChange(): void {
    this.saveEditError = null;
    if (!this.editActualEndEnabled) this.editForm.actualEndDate = toDay(this.project?.actualEndDate);
  }

  readonly actualEndHint = PROJECT_ACTUAL_END_HINT;
  readonly actualEndLockedHint = PROJECT_ACTUAL_END_LOCKED_HINT;

  editActualEndProblem(): string | null {
    const prj = this.project;
    if (!prj) return null;
    return projectActualEndProblem({
      status: this.editForm.status, previousStatus: prj.status,
      end: this.editForm.actualEndDate, storedEnd: toDay(prj.actualEndDate),
      start: this.editForm.actualStartDate, storedStart: toDay(prj.actualStartDate),
      today: this.editToday(),
    });
  }

  /** The header's sponsor names (2026-12-08), '' for none. */
  get sponsorNames(): string {
    return (this.project?.sponsors ?? []).map(s => s.fullName).filter(Boolean).join(', ');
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
      ownerOrgUnitId: null,
      strategicObjectiveId: null,
      priority: ProjectPriority.Medium,
      projectManagerUserId: '',
      plannedStartDate: '', plannedEndDate: '',
      approvedBudget: null,
      status: ProjectStatus.Draft,
      actualStartDate: '',
      actualEndDate: '',
    };
  }

  /** The edited project's internal classification, for the dropdown (shows an inactive one too). */
  get currentClassification(): CurrentProjectClassification | null {
    const prj = this.project;
    return prj?.internalClassificationId
      ? { id: prj.internalClassificationId, name: prj.internalClassificationName, isActive: prj.internalClassificationIsActive }
      : null;
  }

  /** The edited project's owning org unit, for the dropdown (WO-2026-12 F-6); set when the drawer opens. */
  currentOwnerOrgUnit: CurrentOwnerOrgUnit | null = null;

  /** WO-2026-15 ST-2: the edited project's objective, for the shared objective field; set when the drawer opens. */
  currentObjective: CurrentStrategicObjective | null = null;

  openEditForm(): void {
    const prj = this.project;
    if (!prj) return;

    this.currentOwnerOrgUnit = prj.ownerOrgUnitId ? { id: prj.ownerOrgUnitId, name: prj.ownerOrgUnitName } : null;
    this.currentObjective = currentObjectiveOf(prj);
    this.editForm = {
      name: prj.name,
      description: prj.description ?? '',
      projectType: prj.projectType,
      internalClassificationId: prj.internalClassificationId ?? null,
      ownerOrgUnitId: prj.ownerOrgUnitId ?? null,
      strategicObjectiveId: prj.strategicObjectiveId ?? null,
      priority: prj.priority,
      projectManagerUserId: prj.projectManagerUserId,
      plannedStartDate: prj.plannedStartDate ? String(prj.plannedStartDate).substring(0, 10) : '',
      plannedEndDate: prj.plannedEndDate ? String(prj.plannedEndDate).substring(0, 10) : '',
      approvedBudget: prj.approvedBudget ?? null,
      status: prj.status,
      actualStartDate: prj.actualStartDate ? String(prj.actualStartDate).substring(0, 10) : '',
      actualEndDate: toDay(prj.actualEndDate),
    };
    this.editStatusOptions = editableStatusOptions(prj.status, prj.allowedStatuses);
    this.editStatusHint = statusEditHint(prj.status);
    this.refreshLeadPmChoices();

    this.editTriedSave = false;
    this.editScheduleReason = '';
    this.saveEditError = null;
    this.loadEditPeople(prj);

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
    if (this.editForm.projectType !== ProjectType.Strategic) this.editForm.strategicObjectiveId = null;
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
    // The actual end (2026-12-08) — the server's rule, same wording.
    const actualEndProblem = this.editActualEndProblem();
    if (actualEndProblem) {
      this.saveEditError = actualEndProblem;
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
    // WO-2026-11 P-4 (AM-1, D4): no minimum number of milestones and no "every
    // milestone has an action item" check any more — the server dropped both.
    // WO-2026-11 P-3: every item of the project, page by page — the 500 asked for in one
    // request stopped at the API's 100 without saying so, so the check judged a partial list.
    loadAllActionItems(this.actionService, { projectId: this.projectId })
    .pipe(takeUntilDestroyed(this.destroyRef))
    .subscribe({
      next: all => {
        if (missingCount(all) > 0) {
          this.saveEditError = `Could not check every action item of the project (${all.items.length} of ${all.totalCount} loaded). Please try again.`;
          this.saving = false;
          return;
        }
        const actionList = all.items;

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
      ...ownerOrgUnitPatch(this.project?.ownerOrgUnitId, this.editForm.ownerOrgUnitId),
      status:                 this.editForm.status,
      strategicObjectiveId:   this.editForm.strategicObjectiveId || undefined,
      priority:               this.editForm.priority,
      projectManagerUserId:   this.editForm.projectManagerUserId,
      ...peoplePatch(this.originalPeople, this.editPeople),
      plannedStartDate:       this.editForm.plannedStartDate,
      plannedEndDate:         this.editForm.plannedEndDate,
      actualStartDate:        this.editForm.actualStartDate || undefined,
      ...projectActualEndPatch(this.editForm.status, toDay(this.project?.actualEndDate), this.editForm.actualEndDate),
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

  // ── Gantt (WO-2026-11 P-3) ──────────────────────────────
  /** A milestone or item was saved on the Gantt: the banner, the schedule changes and the stats reload. */
  onGanttChanged(): void {
    this.dateConflictsToken = this.dateConflictsToken + 1;
    this.loadStats();
  }

  /**
   * The Gantt's project bar: opens the Edit Project drawer (the header Edit's rule — the Gantt offers it
   * only with `canManageItems` and `Projects.Edit`), with the dates a resized bar proposes. The drawer keeps
   * its own rules (working days, the reason required when the planned end moves later).
   */
  openEditFromGantt(dates: { start: string; end: string } | null): void {
    if (!this.project?.canManageItems || this.showEditForm) return;
    this.openEditForm();
    if (dates) {
      this.editForm.plannedStartDate = dates.start;
      this.editForm.plannedEndDate = dates.end;
    }
  }

  // ── View switch (WO-2026-11 P-3; Risks P-5) ────────────
  /** A choice on the switch is remembered in this browser and written to `?view=` (no history entry). */
  /** WO-2026-12 F-2: the stale badge by the title — from the project response (`isStale`, `daysSinceStatusUpdate`). */
  staleBadgeText(): string {
    const ago = daysAgoLabel(this.project?.daysSinceStatusUpdate);
    return ago ? `Stale · last update ${ago}` : 'Stale · no status update yet';
  }

  /**
   * WO-2026-12 F-2: the Status updates view reports the project's reporting state after
   * loading, a submit or a request — the badge and the request flag follow without
   * reloading the project.
   */
  onStatusUpdateState(state: ProjectStatusUpdateState): void {
    this.staleAfterDays = state.staleAfterDays || this.staleAfterDays;
    if (!this.project || this.project.id !== state.projectId) return;
    this.project = {
      ...this.project,
      isStale: state.isStale,
      lastStatusUpdateAt: state.lastStatusUpdateAt ?? null,
      daysSinceStatusUpdate: state.daysSinceStatusUpdate ?? null,
      canRequestStatusUpdate: state.canRequestStatusUpdate,
    };
  }

  setView(view: ProjectView): void {
    storeProjectView(view);
    this.view.set(view);
    this.router.navigate([], {
      relativeTo: this.route,
      // A notification's ?meeting= belongs to the Meetings view: dropped when another view is chosen.
      queryParams: view !== 'meetings' && this.focusMeetingId() ? { view, meeting: null } : { view },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  }

  // ── Export ─────────────────────────────────────────────
  exportToExcel(): void {
    const prj = this.project;
    if (!prj) return;

    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, XLSX.utils.json_to_sheet(this.projectInfoRows(prj)), 'Project Info');

    const filename = `project-${prj.projectCode}-${new Date().toISOString().slice(0, 10)}.xlsx`;
    XLSX.writeFile(wb, filename);
  }

  /** The Excel export's "Project Info" sheet: one row per field. */
  projectInfoRows(prj: ProjectResponse): Record<string, unknown>[] {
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
      { Field: 'Actual End',              Value: prj.actualEndDate     ? new Date(prj.actualEndDate).toLocaleDateString()     : '' },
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
        { Field: 'Completion',      Value: `${prj.timeCompletion}%` },   // WO-2026-15 PC-1: planned working days passed
        { Field: 'Actions Done',    Value: `${this.stats.progress}%` },   // PC-1 step 2: the dashboards' figure
        { Field: 'Share of Items Done', Value: `${this.stats.completionRate}%` },
        { Field: 'On-Time Rate',    Value: `${this.stats.onTimeRate}%` },
        { Field: 'Escalated',       Value: this.stats.escalatedCount },
      );
    }
    return infoRows;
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
