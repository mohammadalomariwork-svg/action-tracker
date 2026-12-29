import {
  Component, OnInit, ChangeDetectionStrategy,
  inject, signal, computed, HostListener, Injector, afterNextRender,
} from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';

import { ActionItemService }     from '../../../core/services/action-item.service';
import { ToastService }          from '../../../core/services/toast.service';
import { WorkflowService }       from '../../../services/workflow.service';
import { WorkspaceService }      from '../../workspaces/services/workspace.service';
import { ProjectPeopleService }  from '../../../services/project-people.service';

import {
  ActionItem, ActionItemUpdate, ActionStatus, ActionPriority,
  AssignableUser, EscalationInfo,
} from '../../../core/models/action-item.model';
import {
  WorkflowRequest,
  ReviewWorkflowRequest,
  WORKFLOW_STATUS_CONFIG,
  WORKFLOW_TYPE_LABELS,
} from '../../../models/workflow.model';

import { DocumentsSectionComponent } from '../../../shared/components/documents-section/documents-section.component';
import { EmailOriginComponent } from '../../../shared/components/email-origin/email-origin.component';
import { CommitteeOriginComponent } from '../../../shared/components/committee-origin/committee-origin.component';
import { MeetingOriginComponent } from '../../../shared/components/meeting-origin/meeting-origin.component';
import { BreadcrumbComponent }       from '../../../shared/components/breadcrumb/breadcrumb.component';
import { WorkflowReviewDialogComponent } from '../../../shared/components/workflow-review-dialog/workflow-review-dialog.component';
import { WorkingDayHintComponent } from '../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../shared/components/working-days/working-days.component';
import { nonWorkingDatesMessage } from '../../../shared/validators/working-day.validator';
import { isInWorkspaceList } from '../../../shared/utils/workspace-list-access.util';
import { injectWorkspaceCalendar } from '../../../services/workspace-calendar.service';
import { HasPermissionDirective } from '../../../shared';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { ActualDatesFieldsComponent } from '../../../shared/components/actual-dates-fields/actual-dates-fields.component';
import { SubItemsSectionComponent } from './sub-items-section/sub-items-section.component';
import { ActionUpdatesSectionComponent } from './action-updates-section/action-updates-section.component';
import {
  actualDatesPatch, actualDatesProblem, actualEndEditableFor, todayInTimeZone, toDateInput,
  varianceLabel, varianceTone,
} from '../../../shared/utils/actual-dates.util';
import { TagChipsComponent } from '../../../shared/components/tag-chips/tag-chips.component';
import { BaselineVarianceComponent } from '../../../shared/components/baseline-variance/baseline-variance.component';
import { ScheduleReasonComponent } from '../../../shared/components/schedule-reason/schedule-reason.component';
import { DateChangeRequestDialogComponent } from '../../../shared/components/date-change-request-dialog/date-change-request-dialog.component';
import { plannedDatesChanged, scheduleReasonProblem, scheduleReasonValue } from '../../../shared/utils/schedule-baseline.util';
import { TagInputComponent } from '../../../shared/components/tag-input/tag-input.component';
import { ActionStatusOption, actionStatusLabel, withCurrentStatus } from '../../../shared/utils/action-enum.util';
import { actionDueDateClass } from '../../../shared/utils/action-due.util';
import { tagsPatch, tagsProblem } from '../../../shared/utils/tag-rules.util';
import { ActionSourceFieldsComponent } from '../../../shared/components/action-source-fields/action-source-fields.component';
import {
  ActionSourceForm, actionSourceFormOf, actionSourcePatch, actionSourceProblem, emptyActionSourceForm,
} from '../../../shared/utils/action-source.util';

interface EditFormData {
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

@Component({
  selector: 'app-action-detail',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    CommonModule, RouterLink, FormsModule,
    DocumentsSectionComponent, EmailOriginComponent, CommitteeOriginComponent, MeetingOriginComponent,
    BreadcrumbComponent, WorkflowReviewDialogComponent,
    WorkingDayHintComponent, WorkingDaysComponent, HasPermissionDirective, ActualDatesFieldsComponent,
    SubItemsSectionComponent, ActionUpdatesSectionComponent, TagChipsComponent, TagInputComponent,
    BaselineVarianceComponent, ScheduleReasonComponent, DateChangeRequestDialogComponent, ActionSourceFieldsComponent,
  ],
  templateUrl: './action-detail.component.html',
  styleUrl:    './action-detail.component.scss',
})
export class ActionDetailComponent implements OnInit {
  private readonly route        = inject(ActivatedRoute);
  private readonly actionSvc    = inject(ActionItemService);
  private readonly toastSvc     = inject(ToastService);
  private readonly workflowSvc  = inject(WorkflowService);
  private readonly workspaceSvc = inject(WorkspaceService);
  private readonly peopleSvc    = inject(ProjectPeopleService);
  private readonly injector     = inject(Injector);
  private readonly permState    = inject(PermissionStateService);

  readonly item       = signal<ActionItem | null>(null);
  readonly loading    = signal(true);

  // ── Workflow state ──────────────────────────────────
  readonly workflowRequests   = signal<WorkflowRequest[]>([]);
  readonly pendingRequests    = signal<WorkflowRequest[]>([]);
  readonly canReviewWorkflow  = signal(false);
  readonly showDirectionForm  = signal(false);
  directionText = '';
  readonly showReviewDialog   = signal(false);
  readonly selectedRequest    = signal<WorkflowRequest | null>(null);
  readonly showWorkflowHistory = signal(false);
  readonly showEscalateDialog = signal(false);
  readonly escalating         = signal(false);
  escalateReason = '';

  readonly WORKFLOW_STATUS_CONFIG = WORKFLOW_STATUS_CONFIG;
  readonly WORKFLOW_TYPE_LABELS   = WORKFLOW_TYPE_LABELS;

  readonly ActionStatus   = ActionStatus;
  readonly ActionPriority = ActionPriority;
  readonly actionStatusLabel = actionStatusLabel;

  readonly workspaceId = computed(() => this.item()?.workspaceId ?? '');
  /**
   * WO-2026-11 P-2: the caller may work on this item (edit, status, requests,
   * updates, files, sub-items). False for a viewer or sponsor of its project,
   * or a team member on someone else's item.
   */
  readonly canWork = computed(() => this.item()?.canWork !== false);
  /**
   * WO-2026-11 P-4: the Edit drawer — `canWork` and the item's project accepts the change
   * (closed projects refuse it; the actual-dates editor of a Done item stays on `canWork`).
   */
  readonly canEdit = computed(() => this.item()?.canEdit !== false);
  /** WO-2026-11 P-2: reached only through a project role — no workspace link, read-only tags (D5). */
  readonly viaProjectRole = computed(() => !!this.item()?.viaProjectRole);

  /** WO-2026-16 SW-2b: the workspace can be opened — a link, and its own routes; otherwise text, and the item's routes. */
  readonly inWorkspaceList = computed(() => isInWorkspaceList(this.item()));

  // ── Planned dates after the baseline (WO-2026-11 P-4b) ─
  /**
   * The request option: a project item whose planned dates this caller cannot change directly
   * (`plannedDatesFrozen`, per caller) while the server would accept a request from them.
   */
  readonly canRequestDates = computed(() => {
    const ai = this.item();
    return !!ai && !!ai.projectId && !ai.isDeleted && !!ai.plannedDatesFrozen && !!ai.canRequestDateChange;
  });
  readonly showDateRequest = signal(false);
  /** Reason kept with the schedule change when a baselined project item's dates change. */
  editScheduleReason = '';

  // ── Files on the action item (WO-2026-11 A-4) ─────────
  private readonly permissions = toSignal(this.permState.permissions$, { initialValue: [] });
  /** Done / Cancelled lock the item's files (D1); updates still take files. */
  readonly itemFilesLockedNote = computed(() => {
    const ai = this.item();
    if (!ai || (ai.statusCode !== ActionStatus.Done && ai.statusCode !== ActionStatus.Cancelled)) return null;
    const label = ai.statusCode === ActionStatus.Done ? 'Done' : 'Cancelled';
    return `This action item is ${label}, so files can no longer be added or removed here. You can still add files through an action update.`;
  });
  /** The upload form: ActionItems.Edit and an item that is not locked. */
  readonly canUploadItemFiles = computed(() => {
    this.permissions();
    return !this.itemFilesLockedNote() && this.canWork() && this.permState.hasPermission('ActionItems', 'Edit');
  });

  // ── Working calendar (WO-2026-11 C-3) ─────────────────
  readonly calendar = injectWorkspaceCalendar(
    () => this.workspaceId(),
    () => null,
    () => (this.inWorkspaceList() ? null : this.item()?.id));
  /** Dates the item holds now; unchanged dates are never flagged (Q8). */
  readonly originalStartDate = computed(() => this.item()?.startDate?.slice(0, 10) ?? null);
  readonly originalDueDate   = computed(() => this.item()?.dueDate?.slice(0, 10) ?? null);

  // ── Actual dates (WO-2026-11 A-1) ─────────────────────
  /** Today in the workspace calendar's time zone: the latest day an actual date may be. */
  readonly today = computed(() => todayInTimeZone(this.calendar()?.calendar.timeZoneId));
  readonly varianceLabel = varianceLabel;
  readonly varianceTone  = varianceTone;
  /** Inline editor for a Done item's actual dates (a Done item accepts nothing else). */
  readonly showActualDatesForm = signal(false);
  readonly savingActualDates   = signal(false);
  actualDatesForm = { start: '', end: '' };

  readonly breadcrumbItems = computed(() => {
    const ai = this.item();
    const outside = !!ai && !this.inWorkspaceList();
    const items: { label: string; route?: string }[] = [
      outside ? (ai?.projectId ? { label: 'My Projects', route: '/projects/my' } : { label: 'My Actions', route: '/actions' })
        : { label: 'Workspaces', route: '/workspaces' },
    ];
    if (ai) {
      // WO-2026-11 P-2 (D7): the workspace's name is shown; it is not a link for callers without it in their list (SW-2b).
      items.push(outside ? { label: ai.workspaceTitle || '…' } : { label: ai.workspaceTitle || '…', route: '/workspaces/' + ai.workspaceId });
      if (ai.projectId) {
        items.push({ label: ai.projectName || '…', route: '/projects/' + ai.projectId });
      }
      if (ai.milestoneId && ai.projectId) {
        items.push({ label: ai.milestoneName || '…', route: '/projects/' + ai.projectId + '/milestones/' + ai.milestoneId });
      }
      items.push({ label: ai.actionId });
    } else {
      items.push({ label: 'Loading…' });
    }
    return items;
  });

  readonly backRoute = computed(() => {
    const ai = this.item();
    if (ai?.milestoneId && ai?.projectId) {
      return ['/projects', ai.projectId, 'milestones', ai.milestoneId];
    }
    if (ai && !this.inWorkspaceList()) return ai.projectId ? ['/projects', ai.projectId] : ['/actions'];
    return ['/workspaces', ai?.workspaceId ?? ''];
  });

  readonly backLabel = computed(() => {
    const ai = this.item();
    if (ai?.milestoneId) return 'Back to Milestone';
    if (ai && !this.inWorkspaceList()) return ai.projectId ? 'Back to Project' : 'Back to My Actions';
    return 'Back to Workspace';
  });

  // ── Edit form state ──────────────────────────────────
  showEditForm = false;
  saving = false;
  assigneeDropdownOpen = false;
  assigneeSearchTerm = '';
  allUsers: AssignableUser[] = [];
  editingEscalations: EscalationInfo[] = [];
  private originalEscalated = false;
  private originalEscalationText = '';

  editForm: EditFormData = this.emptyEditForm();
  /** Tags in the edit drawer (WO-2026-11 A-5); sent only when they changed. */
  readonly editTags = signal<string[]>([]);
  /** Source, reference and source date in the edit drawer (WO-2026-12 F-5); sent only when they changed. */
  editSource: ActionSourceForm = emptyActionSourceForm();
  editSourceOriginal: ActionSourceForm = emptyActionSourceForm();

  hasTags(ai: ActionItem): boolean { return (ai.tags ?? []).length > 0; }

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
    return withCurrentStatus(this.STATUS_OPTIONS, this.item()?.statusCode);
  }

  ngOnInit(): void {
    const id = this.route.snapshot.paramMap.get('id')!;
    // P-4b (D10): the list drawers link here with ?requestDates=1 to open the request dialog.
    this.openDateRequestOnLoad = this.route.snapshot.queryParamMap.get('requestDates') === '1';
    this.loadItem(id);
    this.loadWorkflowData(id);
  }

  private openDateRequestOnLoad = false;

  /** P-4b: the dates of a project item whose project has a baseline change in this edit (recorded). */
  editDatesRecorded(): boolean {
    const ai = this.item();
    if (!ai?.projectId || ai.plannedDatesFrozen || !(ai.baselineDueDate || ai.addedAfterBaseline)) return false;
    return plannedDatesChanged(
      { start: ai.startDate, end: ai.dueDate },
      { start: this.editForm.startDate, end: this.editForm.dueDate });
  }

  openDateRequest(): void {
    this.showDateRequest.set(true);
  }

  onDateRequestSent(): void {
    this.toastSvc.success('Date change request sent to the project\'s managers.');
    const ai = this.item();
    if (ai) {
      this.loadItem(ai.id);
      this.loadWorkflowData(ai.id);
    }
    afterNextRender(() => document.getElementById('ad-request-dates')?.focus(), { injector: this.injector });
  }

  // ── Data loading ───────────────────────────────────────
  private loadItem(id: string): void {
    this.loading.set(true);
    this.actionSvc.getById(id).subscribe({
      next: r => {
        this.item.set(r.data);
        this.loading.set(false);
        if (r.data?.canWork !== false) this.loadUsers(r.data?.workspaceId ?? '');
        if (this.openDateRequestOnLoad) {
          this.openDateRequestOnLoad = false;
          if (this.canRequestDates()) this.showDateRequest.set(true);
        }
      },
      error: () => {
        this.toastSvc.error('Failed to load action item.');
        this.loading.set(false);
      },
    });
  }

  /**
   * The assignee picker. A project's item (WO-2026-11 P-2): the workspace's
   * assignable users plus the project's team, or — for a caller who reaches it
   * through a project role — only the project's people (D4); current assignees
   * are always kept. Without the workspace in the caller's list: the item's own
   * route (WO-2026-16 SW-2b).
   */
  private loadUsers(workspaceId: string): void {
    const item = this.item();
    const projectId = item?.projectId;
    if (!workspaceId && !projectId) {
      this.allUsers = [];
      return;
    }
    const source = item && !this.inWorkspaceList() ? this.peopleSvc.itemAssignableUsers(item.id)
      : projectId ? this.peopleSvc.assignableUsers(projectId) : this.workspaceSvc.getAssignableUsers(workspaceId);
    source.subscribe({
      next: r => {
        const list = [...(r.data ?? [])];
        // Keep currently-assigned users visible even if they are no longer
        // part of the workspace's admins/members/PMs lists.
        const ai = this.item();
        if (ai) {
          const knownIds = new Set(list.map(u => u.userId));
          for (const a of ai.assignees) {
            if (!knownIds.has(a.userId)) {
              list.push({ userId: a.userId, userName: a.fullName, email: a.email, sources: [] });
            }
          }
        }
        this.allUsers = list;
      },
      error: () => { this.allUsers = []; },
    });
  }

  // ── Edit form ──────────────────────────────────────────
  private emptyEditForm(): EditFormData {
    return {
      title: '', description: '', assigneeIds: [],
      priority: ActionPriority.Medium, status: ActionStatus.ToDo,
      startDate: '', dueDate: '', actualStartDate: '', actualEndDate: '', progress: 0,
      isEscalated: false, escalationExplanation: '',
    };
  }

  openEditForm(): void {
    const ai = this.item();
    if (!ai) return;

    this.editingEscalations = [...(ai.escalations ?? [])]
      .sort((a, b) => new Date(a.createdAt).getTime() - new Date(b.createdAt).getTime());

    let latestExplanation = '';
    if (ai.isEscalated && this.editingEscalations.length > 0) {
      latestExplanation = this.editingEscalations[this.editingEscalations.length - 1].explanation ?? '';
    }

    this.editForm = {
      title:       ai.title,
      description: ai.description,
      assigneeIds: ai.assignees.map(a => a.userId),
      priority:    ai.priorityCode,
      status:      ai.statusCode,
      startDate:   ai.startDate ? ai.startDate.slice(0, 10) : '',
      dueDate:     ai.dueDate.slice(0, 10),
      actualStartDate: toDateInput(ai.actualStartDate),
      actualEndDate:   toDateInput(ai.actualEndDate),
      progress:    ai.progress,
      isEscalated: !!ai.isEscalated,
      escalationExplanation: latestExplanation,
    };

    this.originalEscalated = !!ai.isEscalated;
    this.originalEscalationText = latestExplanation;
    this.editTags.set((ai.tags ?? []).map(t => t.name));
    this.editSourceOriginal = actionSourceFormOf(ai);
    this.editSource = { ...this.editSourceOriginal };
    this.editScheduleReason = '';
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
    this.showEditForm = true;
  }

  cancelEditForm(): void {
    this.showEditForm = false;
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
  }

  onStatusChange(): void {
    if (+this.editForm.status === ActionStatus.Done) {
      this.editForm.progress = 100;
    }
  }

  /**
   * True when this save can set the actual end: the item moves to Done here
   * and the move applies directly. A standalone item's move to Done goes for
   * approval, and the actual end is recorded when it is approved.
   */
  actualEndEditable(): boolean {
    return actualEndEditableFor(this.editForm.status, this.item()?.isStandalone);
  }

  editActualDatesProblem(): string | null {
    const endAllowed = this.actualEndEditable();
    return actualDatesProblem({
      start: this.editForm.actualStartDate,
      end: endAllowed ? this.editForm.actualEndDate : '',
      doneAfterSave: endAllowed,
      today: this.today(),
    });
  }

  saveEdit(): void {
    const ai = this.item();
    if (!ai) return;
    if (!this.editForm.title.trim() || this.editForm.assigneeIds.length === 0 || !this.editForm.dueDate) return;
    if (this.editForm.isEscalated && !this.editForm.escalationExplanation?.trim()) return;

    // Working-day rule — the server applies the same check and stays the authority.
    const dateProblem = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start', value: this.editForm.startDate, original: this.originalStartDate() },
      { field: 'Planned end',   value: this.editForm.dueDate,   original: this.originalDueDate() },
    ]);
    if (dateProblem) {
      this.toastSvc.error(dateProblem);
      return;
    }
    const actualProblem = this.editActualDatesProblem();
    if (actualProblem) {
      this.toastSvc.error(actualProblem);
      return;
    }
    const tagProblem = tagsProblem(this.editTags());
    if (tagProblem) {
      this.toastSvc.error(tagProblem);
      return;
    }
    const sourceProblem = actionSourceProblem(this.editSource, this.today(), this.editSourceOriginal.date);
    if (sourceProblem) {
      this.toastSvc.error(sourceProblem);
      return;
    }
    const reasonProblem = this.editDatesRecorded() ? scheduleReasonProblem(this.editScheduleReason, false) : null;
    if (reasonProblem) {
      this.toastSvc.error(reasonProblem);
      return;
    }

    this.saving = true;

    const escalatedChanged = this.editForm.isEscalated !== this.originalEscalated;
    const explanationChanged = this.editForm.escalationExplanation?.trim() !== this.originalEscalationText.trim();
    const shouldSendEscalation = escalatedChanged || explanationChanged;

    const payload: ActionItemUpdate = {
      title:       this.editForm.title.trim(),
      description: this.editForm.description?.trim() ?? '',
      assigneeIds: this.editForm.assigneeIds,
      priority:    +this.editForm.priority as ActionPriority,
      status:      +this.editForm.status as ActionStatus,
      startDate:   this.editForm.startDate || null,
      dueDate:     this.editForm.dueDate,
      progress:    +this.editForm.progress,
      isEscalated: !!this.editForm.isEscalated,
      escalationExplanation: (this.editForm.isEscalated && shouldSendEscalation)
        ? this.editForm.escalationExplanation?.trim()
        : undefined,
      ...actualDatesPatch(
        { start: ai.actualStartDate, end: ai.actualEndDate },
        { start: this.editForm.actualStartDate, end: this.editForm.actualEndDate },
        this.actualEndEditable()),
      tags: tagsPatch((ai.tags ?? []).map(t => t.name), this.editTags()),
      ...actionSourcePatch(this.editSourceOriginal, this.editSource),   // F-5: only what changed
      // P-4b: kept with the schedule change after the project's baseline.
      scheduleChangeReason: this.editDatesRecorded() ? scheduleReasonValue(this.editScheduleReason) : undefined,
    };

    this.actionSvc.update(ai.id, payload).subscribe({
      next: () => {
        this.saving = false;
        this.showEditForm = false;
        this.toastSvc.success('Action item updated.');
        this.loadItem(ai.id);
      },
      error: (err) => {
        this.saving = false;
        this.toastSvc.error(err?.error?.message ?? 'Failed to update action item.');
      },
    });
  }

  // ── Actual dates of a Done item (WO-2026-11 A-1) ───────
  openActualDatesForm(): void {
    const ai = this.item();
    if (!ai) return;
    this.actualDatesForm = { start: toDateInput(ai.actualStartDate), end: toDateInput(ai.actualEndDate) };
    this.showActualDatesForm.set(true);
    afterNextRender(() => document.getElementById('ad-done-actual-start')?.focus(), { injector: this.injector });
  }

  cancelActualDatesForm(): void {
    this.showActualDatesForm.set(false);
    afterNextRender(() => document.getElementById('ad-edit-actual-dates')?.focus(), { injector: this.injector });
  }

  doneActualDatesProblem(): string | null {
    return actualDatesProblem({
      start: this.actualDatesForm.start, end: this.actualDatesForm.end, doneAfterSave: true, today: this.today(),
    });
  }

  saveActualDates(): void {
    const ai = this.item();
    if (!ai) return;
    const problem = this.doneActualDatesProblem();
    if (problem) {
      this.toastSvc.error(problem);
      return;
    }
    // Only the actual dates: a Done item refuses any other field.
    const patch = actualDatesPatch({ start: ai.actualStartDate, end: ai.actualEndDate }, this.actualDatesForm, true);
    if (Object.keys(patch).length === 0) {
      this.cancelActualDatesForm();
      return;
    }

    this.savingActualDates.set(true);
    this.actionSvc.update(ai.id, patch).subscribe({
      next: r => {
        this.savingActualDates.set(false);
        this.toastSvc.success('Actual dates updated.');
        // The response is the updated item: no reload, so the page does not
        // flash its loading state and focus can return to the button.
        if (r?.data) this.item.set(r.data);
        else this.loadItem(ai.id);
        this.cancelActualDatesForm();   // closes the editor and returns focus to its button
      },
      error: (err) => {
        this.savingActualDates.set(false);
        this.toastSvc.error(err?.error?.message ?? 'Failed to update the actual dates.');
      },
    });
  }

  // ── Assignee helpers ───────────────────────────────────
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
    const idx = this.editForm.assigneeIds.indexOf(userId);
    if (idx >= 0) {
      this.editForm.assigneeIds.splice(idx, 1);
    } else {
      this.editForm.assigneeIds.push(userId);
    }
  }

  isAssigneeSelected(userId: string): boolean {
    return this.editForm.assigneeIds.includes(userId);
  }

  get latestEscalation(): EscalationInfo | null {
    if (this.editingEscalations.length === 0) return null;
    return this.editingEscalations[this.editingEscalations.length - 1];
  }

  // ── Workflow methods ────────────────────────────────────
  private loadWorkflowData(actionItemId: string): void {
    this.workflowSvc.getRequestsForActionItem(actionItemId).subscribe({
      next: r => {
        const all = r.data ?? [];
        this.workflowRequests.set(all);
        this.pendingRequests.set(all.filter(req => req.status === 'Pending'));
      },
      error: () => {},
    });
    this.workflowSvc.canReview(actionItemId).subscribe({
      next: canReview => this.canReviewWorkflow.set(canReview),
      error: () => {},
    });
  }

  openReviewDialog(request: WorkflowRequest): void {
    this.selectedRequest.set(request);
    this.showReviewDialog.set(true);
  }

  onWorkflowReviewed(review: ReviewWorkflowRequest): void {
    const req = this.selectedRequest();
    if (!req) return;

    this.workflowSvc.reviewRequest(req.id, review).subscribe({
      next: () => {
        this.toastSvc.success(review.isApproved ? 'Request approved.' : 'Request rejected.');
        this.showReviewDialog.set(false);
        this.selectedRequest.set(null);
        const id = this.route.snapshot.paramMap.get('id')!;
        this.loadWorkflowData(id);
        this.loadItem(id);
      },
      error: err => {
        this.toastSvc.error(err?.error?.message ?? 'Failed to submit review.');
        this.showReviewDialog.set(false);
      },
    });
  }

  onReviewDialogClosed(): void {
    this.showReviewDialog.set(false);
    this.selectedRequest.set(null);
  }

  submitDirection(): void {
    const ai = this.item();
    if (!ai || !this.directionText.trim()) return;

    this.workflowSvc.giveDirection({
      actionItemId: ai.id,
      directionText: this.directionText.trim(),
    }).subscribe({
      next: () => {
        this.toastSvc.success('Direction submitted.');
        this.directionText = '';
        this.showDirectionForm.set(false);
        const id = this.route.snapshot.paramMap.get('id')!;
        this.loadItem(id);
      },
      error: err => {
        this.toastSvc.error(err?.error?.message ?? 'Failed to submit direction.');
      },
    });
  }

  submitEscalation(): void {
    const ai = this.item();
    if (!ai || !this.escalateReason.trim()) return;

    this.escalating.set(true);
    this.workflowSvc.escalate(ai.id, this.escalateReason.trim()).subscribe({
      next: () => {
        this.toastSvc.success('Action item escalated. Creator and manager(s) have been notified.');
        this.escalateReason = '';
        this.showEscalateDialog.set(false);
        this.escalating.set(false);
        const id = this.route.snapshot.paramMap.get('id')!;
        this.loadItem(id);
      },
      error: err => {
        this.toastSvc.error(err?.error?.message ?? 'Failed to escalate action item.');
        this.escalating.set(false);
      },
    });
  }

  // ── Display helpers ────────────────────────────────────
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
