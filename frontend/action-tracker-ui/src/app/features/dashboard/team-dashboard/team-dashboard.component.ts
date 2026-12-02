import {
  Component, OnInit, OnDestroy, ChangeDetectionStrategy, ChangeDetectorRef,
  inject, signal, computed, effect, untracked, HostListener,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { DatePipe } from '@angular/common';
import { Subject, takeUntil } from 'rxjs';

import { ActionItemService } from '../../../core/services/action-item.service';
import { DashboardAnalyticsService } from '../../../core/services/dashboard-analytics.service';
import { AuthService }       from '../../../core/services/auth.service';
import { ToastService }      from '../../../core/services/toast.service';
import { injectWorkspaceCalendar } from '../../../services/workspace-calendar.service';
import { WorkingDayHintComponent } from '../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../shared/components/working-days/working-days.component';
import { nonWorkingDatesMessage } from '../../../shared/validators/working-day.validator';
import { WorkspaceService }  from '../../workspaces/services/workspace.service';

import {
  ActionItem, ActionItemCreate, ActionItemFilter,
  ActionStatus, ActionPriority, AssignableUser,
} from '../../../core/models/action-item.model';
import { ActionItemsDashboard, MyActionsDashboard } from '../../../core/models/dashboard-analytics.model';
import { AuthUser }          from '../../../core/models/auth.models';
import { WorkspaceList, WorkspaceSummary } from '../../workspaces/models/workspace.model';
import { ActionsRecentData, WidgetState } from '../../../models/dashboard-widget.model';

import { BreadcrumbComponent }    from '../../../shared/components/breadcrumb/breadcrumb.component';
import { HasPermissionDirective } from '../../../shared';

import { DashTabsComponent } from '../shared/dash-tabs.component';
import { DrilldownPanelComponent } from '../shared/drilldown-panel.component';
import { DrilldownRequest } from '../shared/drilldown.model';
import { ProjectsPortfolioWidgetComponent } from '../widgets/projects/projects-portfolio-widget.component';
import { ActionsSummaryWidgetComponent } from '../widgets/actions/actions-summary-widget.component';
import { MyActionsWidgetComponent } from '../widgets/actions/my-actions-widget.component';
import { TeamActivityWidgetComponent } from '../widgets/staff/team-activity-widget.component';
import { RecentActionsWidgetComponent } from '../widgets/actions/recent-actions-widget.component';

const STATUS_OPTIONS: { value: ActionStatus; label: string }[] = [
  { value: ActionStatus.ToDo,       label: 'To Do'       },
  { value: ActionStatus.InProgress, label: 'In Progress' },
  { value: ActionStatus.InReview,   label: 'In Review'   },
  { value: ActionStatus.Done,       label: 'Done'        },
  { value: ActionStatus.Overdue,    label: 'Overdue'     },
];

const PRIORITY_OPTIONS: { value: ActionPriority; label: string }[] = [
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
  progress: number;
}

function greeting(): string {
  const h = new Date().getHours();
  if (h < 12) return 'Good morning';
  if (h < 17) return 'Good afternoon';
  return 'Good evening';
}

/**
 * Dashboard overview. Everything on it leads somewhere: stat cards and chart
 * segments open the list of items behind them (or the deeper dashboard for
 * that area), and every listed item links to its own page.
 *
 * Built from widgets (WO-2026-11 D-2): projects.portfolio (Admin / Manager),
 * actions.summary, actions.my-actions, staff.team-activity and actions.recent. The page
 * makes the requests it always made and hands each widget its part.
 */
@Component({
  selector: 'app-team-dashboard',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule, DatePipe, BreadcrumbComponent, HasPermissionDirective,
    DashTabsComponent, DrilldownPanelComponent,
    ProjectsPortfolioWidgetComponent, ActionsSummaryWidgetComponent, MyActionsWidgetComponent,
    TeamActivityWidgetComponent, RecentActionsWidgetComponent,
    WorkingDayHintComponent, WorkingDaysComponent,
  ],
  templateUrl: './team-dashboard.component.html',
  styleUrl:    './team-dashboard.component.scss',
})
export class TeamDashboardComponent implements OnInit, OnDestroy {
  private readonly actionSvc     = inject(ActionItemService);
  private readonly analytics     = inject(DashboardAnalyticsService);
  private readonly authSvc       = inject(AuthService);
  private readonly toastSvc      = inject(ToastService);
  private readonly workspaceSvc  = inject(WorkspaceService);
  private readonly cdr           = inject(ChangeDetectorRef);
  private readonly destroy$      = new Subject<void>();

  // ── Auth state ────────────────────────────────────────
  readonly currentUser  = toSignal(this.authSvc.currentUser$, { initialValue: null as AuthUser | null });
  readonly greeting     = signal(greeting());
  readonly firstName    = computed(() => {
    const name = this.currentUser()?.displayName;
    return name ? name.split(' ')[0] : 'there';
  });
  readonly isPrivileged = computed(() => {
    const roles = this.currentUser()?.roles ?? [];
    return roles.includes('Admin') || roles.includes('Manager');
  });

  /** Shown in the greeting eyebrow. */
  readonly today = new Date();

  // ── Loading ───────────────────────────────────────────
  readonly loadingMine              = signal(true);
  readonly loadingRecent            = signal(true);
  readonly loadingActions           = signal(true);
  readonly loadingWorkspaceSummary  = signal(false);
  /** Set when a request fails, so a failure is not shown as "nothing to do". */
  readonly mineFailed               = signal(false);
  readonly actionsFailed            = signal(false);

  // ── Data ──────────────────────────────────────────────
  /** The signed-in user's own assignments, pre-aggregated for the charts. */
  readonly mine             = signal<MyActionsDashboard | null>(null);
  /** Everything the user can see: headline figures and team activity. */
  readonly actions          = signal<ActionItemsDashboard | null>(null);
  readonly recentActions    = signal<ActionItem[]>([]);
  readonly workspaceSummary = signal<WorkspaceSummary | null>(null);

  /** What the drill-down drawer is showing; null = closed. */
  readonly drill = signal<DrilldownRequest | null>(null);

  // ── What each widget is drawn from ────────────────────
  readonly portfolioState = computed<WidgetState<WorkspaceSummary>>(() =>
    ({ data: this.workspaceSummary(), loading: this.loadingWorkspaceSummary(), failed: false }));
  /** Headline figures and team activity: the one /api/dashboard/action-items response. */
  readonly actionsState = computed<WidgetState<ActionItemsDashboard>>(() =>
    ({ data: this.actions(), loading: this.loadingActions(), failed: this.actionsFailed() }));
  readonly mineState = computed<WidgetState<MyActionsDashboard>>(() =>
    ({ data: this.mine(), loading: this.loadingMine(), failed: this.mineFailed() }));
  /** A failed request shows as "no items yet", as it always did. */
  readonly recentState = computed<WidgetState<ActionsRecentData>>(() =>
    ({ data: { items: this.recentActions() }, loading: this.loadingRecent(), failed: false }));

  // ── Enums ─────────────────────────────────────────────
  readonly ActionStatus   = ActionStatus;
  readonly ActionPriority = ActionPriority;
  readonly STATUS_OPTIONS   = STATUS_OPTIONS;
  readonly PRIORITY_OPTIONS = PRIORITY_OPTIONS;

  // ── Offcanvas form state ──────────────────────────────
  showActionForm = false;
  actionSaving   = false;
  actionForm: ActionItemFormData = this.emptyActionForm();

  // Working calendar of the drawer's workspace (WO-2026-11 C-3). Create only,
  // so every date entered is checked.
  private readonly formWorkspaceId = signal('');
  readonly calendar = injectWorkspaceCalendar(() => this.formWorkspaceId());
  assigneeDropdownOpen = false;
  assigneeSearchTerm   = '';
  allUsers:      AssignableUser[] = [];
  allWorkspaces: WorkspaceList[]  = [];

  // ── Lifecycle ─────────────────────────────────────────
  constructor() {
    // currentUser is null at ngOnInit time (async auth), so we react to it
    effect(() => {
      if (this.isPrivileged() && !this.workspaceSummary()) {
        untracked(() => this.loadWorkspaceSummary());
      }
    });
  }

  ngOnInit(): void {
    this.loadAnalytics();
    this.loadRecentActions();
    this.loadAllWorkspaces();
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  // ── Data loaders ──────────────────────────────────────
  private loadWorkspaceSummary(): void {
    this.loadingWorkspaceSummary.set(true);
    this.workspaceSvc.getSummary().subscribe({
      next: r => {
        this.workspaceSummary.set(r.data);
        this.loadingWorkspaceSummary.set(false);
      },
      error: () => this.loadingWorkspaceSummary.set(false),
    });
  }

  /** My-actions charts, headline figures and team activity. */
  loadAnalytics(): void {
    this.mineFailed.set(false);
    this.actionsFailed.set(false);

    this.analytics.getMyActions().pipe(takeUntil(this.destroy$)).subscribe({
      next: d => { this.mine.set(d); this.loadingMine.set(false); },
      error: () => { this.loadingMine.set(false); this.mineFailed.set(true); },
    });

    this.analytics.getActionItems().pipe(takeUntil(this.destroy$)).subscribe({
      next: d => { this.actions.set(d); this.loadingActions.set(false); },
      error: () => { this.loadingActions.set(false); this.actionsFailed.set(true); },
    });
  }

  private loadRecentActions(): void {
    const filter: ActionItemFilter = {
      pageNumber: 1, pageSize: 5,
      sortBy: 'createdAt', sortDescending: true,
    };

    this.actionSvc.getAll(filter).subscribe({
      next: r => {
        this.recentActions.set(r.data?.items ?? []);
        this.loadingRecent.set(false);
      },
      error: () => this.loadingRecent.set(false),
    });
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
      progress: 0,
    };
  }

  private loadAllWorkspaces(): void {
    this.workspaceSvc.getWorkspaces()
      .pipe(takeUntil(this.destroy$))
      .subscribe({ next: r => { this.allWorkspaces = r.data ?? []; this.cdr.markForCheck(); } });
  }

  openNewActionForm(): void {
    this.actionForm = this.emptyActionForm();
    this.formWorkspaceId.set('');
    this.allUsers = [];
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
    this.showActionForm = true;
    this.cdr.markForCheck();
  }

  cancelActionForm(): void {
    this.showActionForm = false;
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
    this.cdr.markForCheck();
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

  onStatusChange(): void {
    if (+this.actionForm.status === ActionStatus.Done) {
      this.actionForm.progress = 100;
    }
  }

  @HostListener('document:click')
  onDocumentClick(): void {
    if (this.assigneeDropdownOpen) {
      this.assigneeDropdownOpen = false;
      this.cdr.markForCheck();
    }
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

    // Working-day rule — the server applies the same check and stays the authority.
    const dateProblem = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start', value: this.actionForm.startDate },
      { field: 'Planned end',   value: this.actionForm.dueDate },
    ]);
    if (dateProblem) {
      this.toastSvc.error(dateProblem);
      return;
    }

    this.actionSaving = true;
    this.cdr.markForCheck();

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
    };

    this.actionSvc.create(payload).pipe(takeUntil(this.destroy$)).subscribe({
      next: () => {
        this.actionSaving = false;
        this.showActionForm = false;
        this.toastSvc.success('Action item created.');
        this.loadAnalytics();
        this.loadRecentActions();
        this.cdr.markForCheck();
      },
      error: err => {
        this.actionSaving = false;
        this.toastSvc.error(err?.error?.message ?? 'Failed to save action item.');
        this.cdr.markForCheck();
      },
    });
  }
}
