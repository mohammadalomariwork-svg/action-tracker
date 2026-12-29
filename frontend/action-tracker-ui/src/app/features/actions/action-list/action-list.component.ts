import {
  Component, OnInit, OnDestroy, ChangeDetectionStrategy, ChangeDetectorRef,
  inject, signal, computed, ViewChild, HostListener,
} from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormsModule, ReactiveFormsModule, FormControl } from '@angular/forms';
import { DatePipe } from '@angular/common';
import * as XLSX from 'xlsx';
import { Subject, debounceTime, takeUntil } from 'rxjs';
import { toSignal } from '@angular/core/rxjs-interop';

import { ActionItemService } from '../../../core/services/action-item.service';
import { ToastService }      from '../../../core/services/toast.service';
import { isInWorkspaceList } from '../../../shared/utils/workspace-list-access.util';
import { injectWorkspaceCalendar } from '../../../services/workspace-calendar.service';
import { WorkingDayHintComponent } from '../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../shared/components/working-days/working-days.component';
import { nonWorkingDatesMessage } from '../../../shared/validators/working-day.validator';
import { WorkspaceService }  from '../../workspaces/services/workspace.service';
import { ProjectPeopleService } from '../../../services/project-people.service';
import { showErrorHere } from '../../../core/http/server-reason';
import { AuthService }       from '../../../core/services/auth.service';

import {
  ActionItem, ActionItemMyStats, ActionItemCreate,
  ActionStatus, ActionPriority, AssignableUser, EscalationInfo, ActionSource,
} from '../../../core/models/action-item.model';
import { PagedResult }    from '../../../core/models/api-response.model';
import { WorkspaceList }  from '../../workspaces/models/workspace.model';

import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PageHeaderComponent }    from '../../../shared/components/page-header/page-header.component';
import { BreadcrumbComponent }    from '../../../shared/components/breadcrumb/breadcrumb.component';
import { HasPermissionDirective } from '../../../shared';
import { SubItemCountComponent } from '../../../shared/components/sub-item-count/sub-item-count.component';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { ActualDatesFieldsComponent } from '../../../shared/components/actual-dates-fields/actual-dates-fields.component';
import {
  actualDatesPatch, actualDatesProblem, actualEndEditableFor, todayInTimeZone, toDateInput,
} from '../../../shared/utils/actual-dates.util';
import { ActionStatusOption, withCurrentStatus } from '../../../shared/utils/action-enum.util';
import { actionDueDateClass } from '../../../shared/utils/action-due.util';
import { toActionItemUpdate } from '../../../shared/utils/action-item-payload.util';
import { TagChipsComponent } from '../../../shared/components/tag-chips/tag-chips.component';
import { TagInputComponent } from '../../../shared/components/tag-input/tag-input.component';
import { TagFilterComponent } from '../../../shared/components/tag-filter/tag-filter.component';
import { cleanTags, tagsCell, tagsPatch, tagsProblem } from '../../../shared/utils/tag-rules.util';
import { ActionSourceFieldsComponent } from '../../../shared/components/action-source-fields/action-source-fields.component';
import {
  ACTION_SOURCE_OPTIONS, ActionSourceForm, actionSourceCells, actionSourceCreate, actionSourceFormOf, actionSourcePatch,
  actionSourceProblem, emptyActionSourceForm,
} from '../../../shared/utils/action-source.util';
import { html } from '../../../shared/utils/html-escape.util';
import { ActionItemTagService } from '../../../services/action-item-tag.service';
import { CommitteeInboxSectionComponent } from './committee-inbox/committee-inbox-section.component';
import { TagFilterOption } from '../../../models/action-item-tag.model';

export const STATUS_OPTIONS: { value: ActionStatus; label: string }[] = [
  { value: ActionStatus.ToDo,       label: 'To Do'       },
  { value: ActionStatus.InProgress, label: 'In Progress' },
  { value: ActionStatus.InReview,   label: 'In Review'   },
  { value: ActionStatus.Done,       label: 'Done'        },
  { value: ActionStatus.Overdue,    label: 'Overdue'     },
];

export const PRIORITY_OPTIONS: { value: ActionPriority; label: string }[] = [
  { value: ActionPriority.Critical, label: 'Critical' },
  { value: ActionPriority.High,     label: 'High'     },
  { value: ActionPriority.Medium,   label: 'Medium'   },
  { value: ActionPriority.Low,      label: 'Low'      },
];

interface ActionItemFormData {
  workspaceId: string;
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

import { ScheduleReasonComponent } from '../../../shared/components/schedule-reason/schedule-reason.component';
import { plannedDatesChanged, scheduleReasonValue } from '../../../shared/utils/schedule-baseline.util';
@Component({
  selector: 'app-action-list',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule, ReactiveFormsModule, RouterLink, DatePipe,
    ConfirmDialogComponent, PageHeaderComponent, BreadcrumbComponent,
    HasPermissionDirective, WorkingDayHintComponent, WorkingDaysComponent, ActualDatesFieldsComponent,
    SubItemCountComponent, TagChipsComponent, TagInputComponent, TagFilterComponent, ScheduleReasonComponent,
    ActionSourceFieldsComponent, CommitteeInboxSectionComponent,
  ],
  templateUrl: './action-list.component.html',
  styleUrl:    './action-list.component.scss',
})
export class ActionListComponent implements OnInit, OnDestroy {
  private readonly actionSvc    = inject(ActionItemService);
  private readonly toastSvc     = inject(ToastService);
  private readonly workspaceSvc = inject(WorkspaceService);
  private readonly peopleSvc    = inject(ProjectPeopleService);
  private readonly authSvc      = inject(AuthService);
  private readonly cdr          = inject(ChangeDetectorRef);
  private readonly route        = inject(ActivatedRoute);
  private readonly permState    = inject(PermissionStateService);
  private readonly tagSvc       = inject(ActionItemTagService);
  private readonly destroy$     = new Subject<void>();

  readonly currentUser = toSignal(this.authSvc.currentUser$, { initialValue: null });

  @ViewChild('deleteDialog') deleteDialog!: ConfirmDialogComponent;

  // ── List state (assigned to me) ───────────────────────
  readonly items        = signal<ActionItem[]>([]);
  readonly totalCount   = signal(0);
  readonly loading         = signal(false);
  readonly myStats         = signal<ActionItemMyStats | null>(null);
  readonly statsLoading    = signal(false);
  readonly showDeleted     = signal(false);
  readonly pendingDeleteId = signal<string | null>(null);
  readonly exporting   = signal(false);
  readonly printingPdf = signal(false);

  // ── Assigned through a sub-item (WO-2026-11 A-2) ──────
  // Items where I am assigned to a sub-item but not to the item itself. Their
  // own list: not in the stats cards above or any dashboard count, so every
  // chart still equals its drill-down list.
  readonly viaItems      = signal<ActionItem[]>([]);
  readonly viaTotalCount = signal(0);
  readonly viaLoading    = signal(false);
  readonly viaPageNumber = signal(1);
  readonly viaPageSize   = signal(10);
  readonly viaTotalPages = computed(() => Math.ceil(this.viaTotalCount() / this.viaPageSize()) || 1);
  readonly viaShowingFrom = computed(() => (this.viaPageNumber() - 1) * this.viaPageSize() + 1);
  readonly viaShowingTo   = computed(() => Math.min(this.viaPageNumber() * this.viaPageSize(), this.viaTotalCount()));

  // ── Created by me state ───────────────────────────────
  readonly createdByItems      = signal<ActionItem[]>([]);
  readonly createdByTotalCount = signal(0);
  readonly createdByLoading    = signal(false);
  readonly createdByPageNumber = signal(1);
  readonly createdByPageSize   = signal(10);
  readonly createdByTotalPages = computed(() =>
    Math.ceil(this.createdByTotalCount() / this.createdByPageSize()) || 1);
  readonly createdByShowingFrom = computed(() =>
    (this.createdByPageNumber() - 1) * this.createdByPageSize() + 1);
  readonly createdByShowingTo = computed(() =>
    Math.min(this.createdByPageNumber() * this.createdByPageSize(), this.createdByTotalCount()));

  // ── Filters ───────────────────────────────────────────
  readonly searchCtrl     = new FormControl<string>('');
  readonly filterStatus   = signal<ActionStatus   | null>(null);
  readonly filterPriority = signal<ActionPriority | null>(null);
  /** Tag filter (WO-2026-11 A-5): ids, any of; options = the tags on my items, by workspace (D3). */
  readonly filterTagIds   = signal<string[]>([]);
  /** WO-2026-12 F-5: the source filter (null = all). */
  readonly filterSource   = signal<ActionSource | null>(null);
  readonly tagOptions     = signal<TagFilterOption[]>([]);
  readonly tagOptionsLoading = signal(false);
  readonly pageNumber     = signal(1);
  readonly pageSize       = signal(10);
  readonly sortBy         = signal('dueDate');
  readonly sortDesc       = signal(false);

  readonly hasActiveFilter = computed(() =>
    !!(this.searchCtrl.value?.trim() ||
       this.filterStatus()   !== null ||
       this.filterPriority() !== null ||
       this.filterSource() !== null ||
       this.filterTagIds().length)
  );

  // ── Pagination ────────────────────────────────────────
  readonly totalPages  = computed(() => Math.ceil(this.totalCount() / this.pageSize()) || 1);
  readonly showingFrom = computed(() => (this.pageNumber() - 1) * this.pageSize() + 1);
  readonly showingTo   = computed(() => Math.min(this.pageNumber() * this.pageSize(), this.totalCount()));
  readonly skeletonRows = Array.from({ length: 8 });

  // ── Offcanvas form state ──────────────────────────────
  showActionForm    = false;
  editingActionId: string | null = null;
  /** WO-2026-11 P-4: the edited project item's planned dates are frozen (its `plannedDatesFrozen`). */
  editingDatesFrozen = false;
  actionSaving      = false;
  actionForm: ActionItemFormData = this.emptyActionForm();
  assigneeDropdownOpen  = false;
  assigneeSearchTerm    = '';
  editingEscalations: EscalationInfo[] = [];
  private originalEscalated     = false;

  // ── Working calendar of the form's workspace (WO-2026-11 C-3) ──
  readonly formWorkspaceId = signal('');
  /** Tags in the create / edit panel (WO-2026-11 A-5); on edit sent only when they changed. */
  readonly formTags = signal<string[]>([]);
  private originalTags: string[] = [];
  /**
   * WO-2026-11 P-2: the edited item is reached only through a role on its
   * project — calendar and assignees through the project, read-only tags (D5).
   */
  readonly formViaProjectRole = signal(false);
  /** WO-2026-16 SW-2b: the edited item, when its workspace is not in the caller's list — calendar and assignees through it. */
  readonly formViaItemId = signal<string | null>(null);
  /** Source, reference and source date in the panel (WO-2026-12 F-5); on edit sent only when they changed. */
  formSource: ActionSourceForm = emptyActionSourceForm();
  originalSource: ActionSourceForm = emptyActionSourceForm();
  formWorkspaceTitle = '';
  readonly calendar = injectWorkspaceCalendar(() => this.formWorkspaceId(), () => null, () => this.formViaItemId());
  /** Dates the edited item holds now; unchanged dates are never flagged (Q8). */
  originalDates: { start: string | null; due: string | null } = { start: null, due: null };
  private originalEscalationText = '';

  // ── Actual dates of the edited item (WO-2026-11 A-1) ──
  /** Today in the form workspace's calendar time zone: the latest day an actual date may be. */
  readonly today = computed(() => todayInTimeZone(this.calendar()?.calendar.timeZoneId));
  editingStandalone = false;
  private originalActual: { start: string | null; end: string | null } = { start: null, end: null };

  allUsers:      AssignableUser[] = [];
  allWorkspaces: WorkspaceList[]  = [];

  // ── Expose constants to template ──────────────────────
  readonly ActionStatus     = ActionStatus;
  readonly ActionPriority   = ActionPriority;
  readonly STATUS_OPTIONS   = STATUS_OPTIONS;
  readonly PRIORITY_OPTIONS = PRIORITY_OPTIONS;
  readonly SOURCE_OPTIONS   = ACTION_SOURCE_OPTIONS;
  readonly PAGE_SIZE_OPTIONS = [10, 20, 50];

  // ── Lifecycle ─────────────────────────────────────────
  ngOnInit(): void {
    this.searchCtrl.valueChanges.pipe(
      debounceTime(300),
      takeUntil(this.destroy$),
    ).subscribe(() => {
      this.pageNumber.set(1);
      this.load();
    });

    // A dashboard drill-down can open this page pre-filtered:
    // /actions?status=2 or /actions?priority=4 (enum values).
    const params   = this.route.snapshot.queryParamMap;
    const status   = Number(params.get('status'));
    const priority = Number(params.get('priority'));
    if (status in ActionStatus)     this.filterStatus.set(status as ActionStatus);
    if (priority in ActionPriority) this.filterPriority.set(priority as ActionPriority);

    this.loadStats();
    this.load();
    this.loadCreatedByMe();
    this.loadViaSubItems();
    this.loadAllWorkspaces();
    this.loadTagOptions();
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  // ── Data loading ──────────────────────────────────────
  loadStats(): void {
    this.statsLoading.set(true);
    this.actionSvc.getMyStats().subscribe({
      next: r => { this.myStats.set(r.data ?? null); this.statsLoading.set(false); },
      error: () => this.statsLoading.set(false),
    });
  }

  load(): void {
    this.loading.set(true);
    const filter = {
      pageNumber:     this.pageNumber(),
      pageSize:       this.pageSize(),
      sortBy:         this.sortBy(),
      sortDescending: this.sortDesc(),
      searchTerm:     this.searchCtrl.value?.trim() || undefined,
      status:         this.filterStatus()   ?? undefined,
      priority:       this.filterPriority() ?? undefined,
      includeDeleted: this.showDeleted() || undefined,
      tagIds:         this.filterTagIds().length ? this.filterTagIds() : undefined,
      source:         this.filterSource() ?? undefined,
    };

    this.actionSvc.getMyActions(filter).subscribe({
      next: r => {
        const paged: PagedResult<ActionItem> = r.data;
        this.items.set(paged.items);
        this.totalCount.set(paged.totalCount);
        this.loading.set(false);
      },
      error: err => {
        this.loading.set(false);
        // 503 = the tag filter while the server's tag tables are missing (WO-2026-11 A-5): the error
        // toast already gives the server's reason.
        if (err?.status !== 503) this.toastSvc.error('Failed to load action items.');
      },
    });
  }

  loadCreatedByMe(): void {
    this.createdByLoading.set(true);
    this.actionSvc.getCreatedByMe({
      pageNumber:     this.createdByPageNumber(),
      pageSize:       this.createdByPageSize(),
      sortBy:         'dueDate',
      sortDescending: false,
    }).subscribe({
      next: r => {
        const paged: PagedResult<ActionItem> = r.data;
        this.createdByItems.set(paged.items);
        this.createdByTotalCount.set(paged.totalCount);
        this.createdByLoading.set(false);
      },
      error: () => {
        this.createdByLoading.set(false);
        this.toastSvc.error('Failed to load created-by-me items.');
      },
    });
  }

  createdByPrevPage(): void {
    if (this.createdByPageNumber() > 1) {
      this.createdByPageNumber.update(p => p - 1);
      this.loadCreatedByMe();
    }
  }

  createdByNextPage(): void {
    if (this.createdByPageNumber() < this.createdByTotalPages()) {
      this.createdByPageNumber.update(p => p + 1);
      this.loadCreatedByMe();
    }
  }

  onCreatedByPageSizeChange(size: number): void {
    this.createdByPageSize.set(+size);
    this.createdByPageNumber.set(1);
    this.loadCreatedByMe();
  }

  // ── Assigned through a sub-item (WO-2026-11 A-2) ──────
  loadViaSubItems(): void {
    // The endpoint needs ActionItems.View; skip it (no "Access denied" toast) without.
    if (!this.permState.hasPermission('ActionItems', 'View')) {
      this.viaItems.set([]);
      this.viaTotalCount.set(0);
      return;
    }
    this.viaLoading.set(true);
    this.actionSvc.getAssignedViaSubItems({
      pageNumber:     this.viaPageNumber(),
      pageSize:       this.viaPageSize(),
      sortBy:         'dueDate',
      sortDescending: false,
    }).subscribe({
      next: r => {
        const paged: PagedResult<ActionItem> = r.data;
        this.viaItems.set(paged.items);
        this.viaTotalCount.set(paged.totalCount);
        this.viaLoading.set(false);
      },
      error: () => {
        this.viaLoading.set(false);
        this.toastSvc.error('Failed to load items assigned through a sub-item.');
      },
    });
  }

  viaPrevPage(): void {
    if (this.viaPageNumber() > 1) {
      this.viaPageNumber.update(p => p - 1);
      this.loadViaSubItems();
    }
  }

  viaNextPage(): void {
    if (this.viaPageNumber() < this.viaTotalPages()) {
      this.viaPageNumber.update(p => p + 1);
      this.loadViaSubItems();
    }
  }

  onViaPageSizeChange(size: number): void {
    this.viaPageSize.set(+size);
    this.viaPageNumber.set(1);
    this.loadViaSubItems();
  }

  onWorkspaceChange(workspaceId: string): void {
    this.formWorkspaceId.set(workspaceId ?? '');
    if (!workspaceId) {
      this.allUsers = [];
      this.actionForm.assigneeIds = [];
      this.cdr.markForCheck();
      return;
    }
    this.workspaceSvc.getAssignableUsers(workspaceId)
      .pipe(takeUntil(this.destroy$))
      .subscribe({
        next: r => {
          this.allUsers = r.data ?? [];
          const validIds = new Set(this.allUsers.map(u => u.userId));
          const before = this.actionForm.assigneeIds.length;
          this.actionForm.assigneeIds = this.actionForm.assigneeIds.filter(id => validIds.has(id));
          if (before > 0 && this.actionForm.assigneeIds.length < before) {
            this.toastSvc.info('Assignees were cleared because the workspace changed — please select new assignees.');
          }
          this.cdr.markForCheck();
        },
        error: () => { this.allUsers = []; this.cdr.markForCheck(); },
      });
  }

  private loadAllWorkspaces(): void {
    this.workspaceSvc.getWorkspaces()
      .pipe(takeUntil(this.destroy$))
      .subscribe({ next: r => { this.allWorkspaces = r.data ?? []; this.cdr.markForCheck(); } });
  }

  /** My Actions tag filter options (WO-2026-11 A-5) — needs ActionItems.View. */
  loadTagOptions(): void {
    if (!this.permState.hasPermission('ActionItems', 'View')) return;
    this.tagOptionsLoading.set(true);
    this.tagSvc.myActionTags().pipe(takeUntil(this.destroy$)).subscribe({
      next: r => {
        this.tagOptions.set((r.data ?? []).map(o => ({ id: o.id, name: o.name, group: o.workspaceTitle, count: o.itemCount })));
        this.tagOptionsLoading.set(false);
      },
      error: () => { this.tagOptions.set([]); this.tagOptionsLoading.set(false); },
    });
  }

  // ── Filter helpers ────────────────────────────────────
  applyFilter(): void {
    this.pageNumber.set(1);
    this.load();
  }

  clearFilters(): void {
    this.searchCtrl.setValue('', { emitEvent: false });
    this.filterStatus.set(null);
    this.filterPriority.set(null);
    this.filterSource.set(null);
    this.filterTagIds.set([]);
    this.pageNumber.set(1);
    this.load();
  }

  onSortChange(key: string): void {
    if (this.sortBy() === key) {
      this.sortDesc.update(d => !d);
    } else {
      this.sortBy.set(key);
      this.sortDesc.set(false);
    }
    this.pageNumber.set(1);
    this.load();
  }

  // ── Pagination ────────────────────────────────────────
  prevPage(): void {
    if (this.pageNumber() > 1) { this.pageNumber.update(p => p - 1); this.load(); }
  }

  nextPage(): void {
    if (this.pageNumber() < this.totalPages()) { this.pageNumber.update(p => p + 1); this.load(); }
  }

  onPageSizeChange(size: number): void {
    this.pageSize.set(+size);
    this.pageNumber.set(1);
    this.load();
  }

  toggleShowDeleted(): void {
    this.showDeleted.update(v => !v);
    this.pageNumber.set(1);
    this.load();
  }

  // ── Offcanvas form ────────────────────────────────────
  private emptyActionForm(): ActionItemFormData {
    return {
      workspaceId: '',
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

  /** True when this save can set the actual end (editing, moving to Done directly). */
  actualEndEditable(): boolean {
    return !!this.editingActionId && actualEndEditableFor(this.actionForm.status, this.editingStandalone);
  }

  /** The edit form's statuses: a Deferred or Cancelled item keeps its own. */
  get editStatusOptions(): ActionStatusOption[] {
    return withCurrentStatus(this.STATUS_OPTIONS, this.editingItemRef?.statusCode);
  }

  // ── Planned dates after the baseline (WO-2026-11 P-4b) ─
  /** The project item being edited (its flags), null for a new item. */
  editingItemRef: ActionItem | null = null;
  /** Reason kept with the schedule change when a baselined project item's dates change. */
  scheduleReason = '';

  /** P-4b (D10): a worker who cannot change the dates is sent to the action page's request dialog. */
  canRequestItemDates(): boolean {
    const it = this.editingItemRef;
    return !!it?.projectId && this.editingDatesFrozen && !!it.canRequestDateChange;
  }

  /** P-4b (rule 6): this edit changes the planned dates of an item whose project has a baseline. */
  itemDatesRecorded(): boolean {
    const it = this.editingItemRef;
    if (!it?.projectId || this.editingDatesFrozen || !(it.baselineDueDate || it.addedAfterBaseline)) return false;
    return plannedDatesChanged(
      { start: this.originalDates.start, end: this.originalDates.due },
      { start: this.actionForm.startDate, end: this.actionForm.dueDate });
  }

  onStatusChange(): void {
    if (+this.actionForm.status === ActionStatus.Done) {
      this.actionForm.progress = 100;
    }
  }

  openNewActionForm(): void {
    this.editingActionId = null;
    this.editingDatesFrozen = false;
    this.editingItemRef = null;
    this.actionForm = this.emptyActionForm();
    this.formWorkspaceId.set('');
    this.formViaProjectRole.set(false);
    this.formViaItemId.set(null);
    this.formTags.set([]);
    this.originalTags = [];
    this.formSource = emptyActionSourceForm();
    this.originalSource = emptyActionSourceForm();
    this.originalDates = { start: null, due: null };
    // Assignees can't be pre-selected — list is workspace-scoped and workspace starts empty.
    this.allUsers = [];
    this.editingEscalations = [];
    this.originalEscalated = false;
    this.originalEscalationText = '';
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
    this.showActionForm = true;
    this.cdr.markForCheck();
  }

  openEditActionForm(item: ActionItem): void {
    this.editingActionId = item.id;
    this.editingDatesFrozen = !!item.plannedDatesFrozen;   // WO-2026-11 P-4, per caller since P-4b
    this.editingItemRef = item;
    this.scheduleReason = '';
    this.editingEscalations = [...(item.escalations ?? [])]
      .sort((a, b) => new Date(a.createdAt).getTime() - new Date(b.createdAt).getTime());

    let latestExplanation = '';
    if (item.isEscalated && this.editingEscalations.length > 0) {
      latestExplanation = this.editingEscalations[this.editingEscalations.length - 1].explanation ?? '';
    }

    this.actionForm = {
      workspaceId: (item as any).workspaceId ?? '',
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
      isEscalated: !!item.isEscalated,
      escalationExplanation: latestExplanation,
    };
    this.formWorkspaceId.set(this.actionForm.workspaceId);
    this.formWorkspaceTitle = item.workspaceTitle;
    this.formViaProjectRole.set(!!item.viaProjectRole);
    this.formViaItemId.set(isInWorkspaceList(item) ? null : item.id);
    this.originalTags = (item.tags ?? []).map(t => t.name);
    this.formTags.set([...this.originalTags]);
    this.originalSource = actionSourceFormOf(item);
    this.formSource = { ...this.originalSource };
    this.originalDates = { start: this.actionForm.startDate || null, due: this.actionForm.dueDate || null };
    this.originalActual = { start: item.actualStartDate, end: item.actualEndDate };
    this.editingStandalone = item.isStandalone;

    this.originalEscalated = !!item.isEscalated;
    this.originalEscalationText = latestExplanation;
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
    this.showActionForm = true;
    this.cdr.markForCheck();

    // Load assignable users so the picker is populated on edit. A project's item
    // (WO-2026-11 P-2): the workspace's users plus the project's team, or only
    // the project's people through a project role (D4); current assignees stay.
    if (this.actionForm.workspaceId || item.projectId) {
      const source = !isInWorkspaceList(item)
        ? this.peopleSvc.itemAssignableUsers(item.id)
        : item.projectId
        ? this.peopleSvc.assignableUsers(item.projectId)
        : this.workspaceSvc.getAssignableUsers(this.actionForm.workspaceId);
      source
        .pipe(takeUntil(this.destroy$))
        .subscribe({
          next: r => {
            const list = [...(r.data ?? [])];
            const known = new Set(list.map(u => u.userId));
            for (const a of item.assignees) {
              if (!known.has(a.userId)) list.push({ userId: a.userId, userName: a.fullName, email: a.email, sources: [] });
            }
            this.allUsers = list;
            this.cdr.markForCheck();
          },
          error: err => { showErrorHere(err); this.allUsers = []; this.cdr.markForCheck(); },
        });
    }
  }

  cancelActionForm(): void {
    this.showActionForm = false;
    this.editingActionId = null;
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
    this.cdr.markForCheck();
  }

  @HostListener('document:click')
  onDocumentClick(): void {
    if (this.assigneeDropdownOpen) {
      this.assigneeDropdownOpen = false;
      this.cdr.markForCheck();
    }
  }

  get latestEscalation(): EscalationInfo | null {
    return this.editingEscalations.length > 0
      ? this.editingEscalations[this.editingEscalations.length - 1]
      : null;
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
    if (idx >= 0) this.actionForm.assigneeIds.splice(idx, 1);
    else          this.actionForm.assigneeIds.push(userId);
  }

  isAssigneeSelected(userId: string): boolean {
    return this.actionForm.assigneeIds.includes(userId);
  }

  saveAction(): void {
    if (!this.actionForm.title.trim() || !this.actionForm.workspaceId ||
        this.actionForm.assigneeIds.length === 0 || !this.actionForm.dueDate) return;
    if (this.actionForm.isEscalated && !this.actionForm.escalationExplanation?.trim()) return;

    // Working-day rule — the server applies the same check and stays the authority.
    const dateProblem = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start', value: this.actionForm.startDate, original: this.originalDates.start },
      { field: 'Planned end',   value: this.actionForm.dueDate,   original: this.originalDates.due },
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
    const tagProblem = tagsProblem(this.formTags());
    if (tagProblem) {
      this.toastSvc.error(tagProblem);
      return;
    }
    const sourceProblem = actionSourceProblem(this.formSource, this.today(), this.originalSource.date);
    if (sourceProblem) {
      this.toastSvc.error(sourceProblem);
      return;
    }

    this.actionSaving = true;
    this.cdr.markForCheck();

    const escalatedChanged    = this.actionForm.isEscalated !== this.originalEscalated;
    const explanationChanged  = this.actionForm.escalationExplanation?.trim() !== this.originalEscalationText.trim();
    const shouldSendEscalation = escalatedChanged || explanationChanged;

    const payload: ActionItemCreate = {
      title:       this.actionForm.title.trim(),
      description: this.actionForm.description?.trim() ?? '',
      workspaceId: this.actionForm.workspaceId,
      isStandalone: true,
      assigneeIds: this.actionForm.assigneeIds,
      priority:    +this.actionForm.priority as ActionPriority,
      status:      +this.actionForm.status as ActionStatus,
      startDate:   this.actionForm.startDate || null,
      dueDate:     this.actionForm.dueDate,
      progress:    +this.actionForm.progress,
      isEscalated: !!this.actionForm.isEscalated,
      escalationExplanation: (this.actionForm.isEscalated && shouldSendEscalation)
        ? this.actionForm.escalationExplanation?.trim()
        : undefined,
    };

    // An edit never sends isStandalone: it would detach a project item (A-1b).
    const obs$ = this.editingActionId
      ? this.actionSvc.update(this.editingActionId, {
          ...toActionItemUpdate(payload),
          ...actualDatesPatch(this.originalActual,
            { start: this.actionForm.actualStartDate, end: this.actionForm.actualEndDate }, endAllowed),
          tags: tagsPatch(this.originalTags, this.formTags()),
          ...actionSourcePatch(this.originalSource, this.formSource),   // F-5: only what changed
          scheduleChangeReason: this.itemDatesRecorded() ? scheduleReasonValue(this.scheduleReason) : undefined,   // P-4b
        })
      : this.actionSvc.create({
          ...payload, tags: this.formTags().length ? cleanTags(this.formTags()) : undefined, ...actionSourceCreate(this.formSource),
        });

    obs$.pipe(takeUntil(this.destroy$)).subscribe({
      next: () => {
        const wasNew = !this.editingActionId;
        this.actionSaving = false;
        this.showActionForm = false;
        this.editingActionId = null;
        this.toastSvc.success(wasNew ? 'Action item created.' : 'Action item updated.');
        this.load();
        this.loadStats();
        this.loadViaSubItems();
        this.loadTagOptions();
        if (wasNew) this.loadCreatedByMe();
        this.cdr.markForCheck();
      },
      error: err => {
        this.actionSaving = false;
        this.toastSvc.error(err?.error?.message ?? 'Failed to save action item.');
        this.cdr.markForCheck();
      },
    });
  }

  /**
   * WO-2026-15 CM-2: an action item was created from a committee action — it is assigned to me and created by me,
   * so the lists and the cards are read again (the section itself is not part of the cards).
   */
  onCommitteeConverted(): void {
    this.load();
    this.loadStats();
    this.loadCreatedByMe();
    this.loadTagOptions();
  }

  // ── Delete ────────────────────────────────────────────
  confirmDelete(id: string): void {
    this.pendingDeleteId.set(id);
    this.deleteDialog.open();
  }

  onDeleteConfirmed(confirmed: boolean): void {
    const id = this.pendingDeleteId();
    this.pendingDeleteId.set(null);
    if (!confirmed || id === null) return;

    this.actionSvc.delete(id).subscribe({
      next: () => {
        this.items.update(list => list.filter(i => i.id !== id));
        this.totalCount.update(c => c - 1);
        this.toastSvc.success('Action item deleted.');
        this.loadStats();
      },
      // The server's reason (e.g. a 403 from the ownership rule), so the interceptor's identical toast is dropped.
      error: err => this.toastSvc.error(err?.error?.message ?? 'Failed to delete action item.'),
    });
  }

  // ── Badge helpers (same as workspace-detail) ──────────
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

  // ── Due-date helpers ──────────────────────────────────
  /** Done items are never marked (shared/utils/action-due.util.ts). */
  dueDateClass(item: ActionItem): string {
    return actionDueDateClass(item);
  }

  assigneeNames(item: ActionItem): string {
    return item.assignees?.map(a => a.fullName).join(', ') || '—';
  }

  assigneeInitial(item: ActionItem): string {
    return item.assignees?.[0]?.fullName?.charAt(0)?.toUpperCase() || '?';
  }

  // ── Export to Excel ───────────────────────────────────
  exportToExcel(): void {
    this.exporting.set(true);
    this.cdr.markForCheck();

    this.actionSvc.getAllMyActions().pipe(takeUntil(this.destroy$)).subscribe({
      next: r => {
        const items = r.data?.items ?? [];
        const stats = this.myStats();

        const wb = XLSX.utils.book_new();

        // ── Sheet 1: Summary ──────────────────────────
        const summaryRows = [
          ['My Action Items – Summary', ''],
          ['Generated', new Date().toLocaleString()],
          [''],
          ['Metric', 'Value'],
          ['Total Actions',      stats?.totalCount          ?? 0],
          ['Critical',           stats?.criticalCount       ?? 0],
          ['In Progress',        stats?.inProgressCount     ?? 0],
          ['Completed',          stats?.completedCount      ?? 0],
          ['Overdue',            stats?.overdueCount        ?? 0],
          ['Completion Rate',    `${stats?.completionRate   ?? 0}%`],
          ['On-Time Completion', `${stats?.onTimeCompletionRate ?? 0}%`],
        ];
        const ws1 = XLSX.utils.aoa_to_sheet(summaryRows);
        ws1['!cols'] = [{ wch: 24 }, { wch: 20 }];
        XLSX.utils.book_append_sheet(wb, ws1, 'Summary');

        // ── Sheet 2: Actions ──────────────────────────
        const header = [
          'ID', 'Title', 'Workspace', 'Project', 'Milestone',
          'Priority', 'Status', 'Assignees',
          'Planned Start', 'Planned End', 'Actual Start', 'Actual End', 'Progress (%)',
          'Escalated', 'Tags', 'Source', 'Source Reference', 'Created', 'Updated',
        ];
        const rows = items.map(i => [
          i.actionId,
          i.title,
          i.workspaceTitle ?? '',
          i.projectName   ?? '',
          i.milestoneName ?? '',
          i.priorityLabel,
          i.statusLabel,
          (i.assignees ?? []).map(a => a.fullName).join(', '),
          i.startDate ? i.startDate.slice(0, 10) : '',
          i.dueDate.slice(0, 10),
          toDateInput(i.actualStartDate),
          toDateInput(i.actualEndDate),
          i.progress,
          i.isEscalated ? 'Yes' : 'No',
          tagsCell(i.tags),
          ...actionSourceCells(i),
          i.createdAt ? new Date(i.createdAt).toLocaleDateString() : '',
          i.updatedAt ? new Date(i.updatedAt).toLocaleDateString() : '',
        ]);
        const ws2 = XLSX.utils.aoa_to_sheet([header, ...rows]);
        ws2['!cols'] = [
          { wch: 10 }, { wch: 40 }, { wch: 24 }, { wch: 20 }, { wch: 20 },
          { wch: 12 }, { wch: 14 }, { wch: 30 },
          { wch: 14 }, { wch: 14 }, { wch: 14 }, { wch: 14 }, { wch: 14 },
          { wch: 10 }, { wch: 30 }, { wch: 18 }, { wch: 30 }, { wch: 16 }, { wch: 16 },
        ];
        XLSX.utils.book_append_sheet(wb, ws2, 'My Actions');

        XLSX.writeFile(wb, `my-actions-${new Date().toISOString().slice(0, 10)}.xlsx`);
        this.exporting.set(false);
        this.cdr.markForCheck();
      },
      error: () => {
        this.toastSvc.error('Excel export failed.');
        this.exporting.set(false);
        this.cdr.markForCheck();
      },
    });
  }

  // ── Print as PDF ──────────────────────────────────────
  printAsPdf(): void {
    this.printingPdf.set(true);
    this.cdr.markForCheck();

    this.actionSvc.getAllMyActions().pipe(takeUntil(this.destroy$)).subscribe({
      next: r => {
        const items = r.data?.items ?? [];
        const stats = this.myStats();
        const now   = new Date().toLocaleDateString('en-US', { year: 'numeric', month: 'long', day: 'numeric' });

        // Every value goes through `html`, which HTML-encodes it: the print window
        // is same-origin, so markup in a title or a name must stay text.
        const priorityBadge = (i: ActionItem) => {
          const map: Record<number, string> = { 4: '#dc3545', 3: '#fd7e14', 2: '#0dcaf0', 1: '#6c757d' };
          return html`<span style="background:${map[i.priorityCode] ?? '#6c757d'};color:#fff;padding:2px 8px;border-radius:4px;font-size:11px;">${i.priorityLabel}</span>`;
        };
        const statusBadge = (i: ActionItem) => {
          const map: Record<number, string> = { 1: '#6c757d', 2: '#0d6efd', 3: '#ffc107', 4: '#198754', 5: '#dc3545' };
          const fg = i.statusCode === ActionStatus.InReview ? '#000' : '#fff';
          return html`<span style="background:${map[i.statusCode] ?? '#6c757d'};color:${fg};padding:2px 8px;border-radius:4px;font-size:11px;">${i.statusLabel}</span>`;
        };
        const description = (text: string) =>
          html`<br><small style="color:#666">${text.slice(0, 80)}${text.length > 80 ? '…' : ''}</small>`;

        const rows = items.map(i => html`
          <tr>
            <td>${i.actionId}</td>
            <td><strong>${i.title}</strong>${i.description ? description(i.description) : ''}</td>
            <td>${i.workspaceTitle ?? ''}</td>
            <td>${(i.assignees ?? []).map(a => a.fullName).join(', ')}</td>
            <td>${priorityBadge(i)}</td>
            <td>${statusBadge(i)}</td>
            <td style="text-align:center">${i.progress}%</td>
            <td>${String(i.dueDate ?? '').slice(0, 10)}</td>
            <td style="text-align:center">${i.isEscalated ? '🚨' : ''}</td>
          </tr>`);

        const page = html`<!DOCTYPE html><html lang="en"><head>
          <meta charset="UTF-8"/>
          <title>My Action Items – ${now}</title>
          <style>
            @page { size: A4 landscape; margin: 15mm; }
            * { box-sizing: border-box; }
            body { font-family: Arial, sans-serif; font-size: 12px; color: #212529; margin: 0; }
            h1 { font-size: 20px; margin: 0 0 4px; color: #0d6efd; }
            .subtitle { color: #666; margin: 0 0 16px; font-size: 12px; }
            .stats { display: grid; grid-template-columns: repeat(7, 1fr); gap: 8px; margin-bottom: 20px; }
            .stat-card { border: 1px solid #dee2e6; border-radius: 6px; padding: 8px 12px; text-align: center; }
            .stat-card .val { font-size: 22px; font-weight: 700; color: #0d6efd; }
            .stat-card .lbl { font-size: 10px; color: #666; }
            table { width: 100%; border-collapse: collapse; font-size: 11px; }
            th { background: #0d6efd; color: #fff; padding: 6px 8px; text-align: left; }
            td { padding: 5px 8px; border-bottom: 1px solid #e9ecef; vertical-align: top; }
            tr:nth-child(even) td { background: #f8f9fa; }
            .footer { margin-top: 12px; text-align: right; font-size: 10px; color: #999; }
          </style>
        </head><body>
          <h1>My Action Items</h1>
          <p class="subtitle">Printed on ${now} &nbsp;|&nbsp; Total: ${items.length} items</p>
          <div class="stats">
            <div class="stat-card"><div class="val">${stats?.totalCount??0}</div><div class="lbl">Total</div></div>
            <div class="stat-card"><div class="val">${stats?.criticalCount??0}</div><div class="lbl">Critical</div></div>
            <div class="stat-card"><div class="val">${stats?.inProgressCount??0}</div><div class="lbl">In Progress</div></div>
            <div class="stat-card"><div class="val">${stats?.completedCount??0}</div><div class="lbl">Completed</div></div>
            <div class="stat-card"><div class="val">${stats?.overdueCount??0}</div><div class="lbl">Overdue</div></div>
            <div class="stat-card"><div class="val">${stats?.completionRate??0}%</div><div class="lbl">Completion Rate</div></div>
            <div class="stat-card"><div class="val">${stats?.onTimeCompletionRate??0}%</div><div class="lbl">On-Time Rate</div></div>
          </div>
          <table>
            <thead><tr>
              <th>ID</th><th>Title</th><th>Workspace</th><th>Assignees</th>
              <th>Priority</th><th>Status</th><th>Progress</th><th>Planned End</th><th>Esc.</th>
            </tr></thead>
            <tbody>${rows}</tbody>
          </table>
          <div class="footer">Action Tracker &nbsp;|&nbsp; ${now}</div>
          <script>window.onload=function(){window.print();window.onafterprint=function(){window.close();};}<\/script>
        </body></html>`;

        const win = window.open('', '_blank', 'width=1200,height=800');
        if (win) {
          win.document.write(page.value);
          win.document.close();
        }
        this.printingPdf.set(false);
        this.cdr.markForCheck();
      },
      error: () => {
        this.toastSvc.error('Failed to prepare print view.');
        this.printingPdf.set(false);
        this.cdr.markForCheck();
      },
    });
  }

  trackById(_: number, item: ActionItem): string { return item.id; }
}
