import {
  ChangeDetectionStrategy, ChangeDetectorRef, Component, DestroyRef, ElementRef, HostListener, Injector,
  afterNextRender, computed, effect, inject, output, signal, untracked, viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';

import { ActionItemService } from '../../../core/services/action-item.service';
import { ToastService } from '../../../core/services/toast.service';
import { ActionItemCreate, ActionPriority, ActionStatus, AssignableUser } from '../../../core/models/action-item.model';
import { injectWorkspaceCalendar } from '../../../services/workspace-calendar.service';
import { WorkingDayHintComponent } from '../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../shared/components/working-days/working-days.component';
import { nonWorkingDatesMessage } from '../../../shared/validators/working-day.validator';
import { WorkspaceList } from '../../workspaces/models/workspace.model';
import { WorkspaceService } from '../../workspaces/services/workspace.service';
import { NewActionLauncher } from './new-action-launcher';
import { ActionSourceFieldsComponent } from '../../../shared/components/action-source-fields/action-source-fields.component';
import {
  ActionSourceForm, actionSourceCreate, actionSourceProblem, emptyActionSourceForm,
} from '../../../shared/utils/action-source.util';
import { todayInTimeZone } from '../../../shared/utils/actual-dates.util';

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

/**
 * The New Action drawer of a dashboard (WO-2026-11 D-3) — the Overview's form, moved.
 * Place it beside the dashboard, not inside a blurred or transformed box: it is fixed to
 * the window. The workspaces are loaded when it opens.
 */
@Component({
  selector: 'app-new-action-drawer',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, WorkingDayHintComponent, WorkingDaysComponent, ActionSourceFieldsComponent],
  templateUrl: './new-action-drawer.component.html',
  styleUrl: './new-action-drawer.component.scss',
})
export class NewActionDrawerComponent {
  private readonly actionSvc    = inject(ActionItemService);
  private readonly workspaceSvc = inject(WorkspaceService);
  private readonly toastSvc     = inject(ToastService);
  private readonly launcher     = inject(NewActionLauncher);
  private readonly cdr          = inject(ChangeDetectorRef);
  private readonly destroyRef   = inject(DestroyRef);
  private readonly injector     = inject(Injector);

  /** An action item was created: the dashboard's figures changed. */
  readonly created = output<void>();

  readonly opened = this.launcher.opened;
  private readonly firstField = viewChild<ElementRef<HTMLElement>>('firstField');

  readonly STATUS_OPTIONS   = STATUS_OPTIONS;
  readonly PRIORITY_OPTIONS = PRIORITY_OPTIONS;

  actionSaving = false;
  actionForm: ActionItemFormData = this.emptyActionForm();

  // Working calendar of the drawer's workspace (WO-2026-11 C-3). Create only,
  // so every date entered is checked.
  private readonly formWorkspaceId = signal('');
  readonly calendar = injectWorkspaceCalendar(() => this.formWorkspaceId());
  /** Today in the workspace calendar's time zone: the latest day a source date may be (F-5). */
  readonly today = computed(() => todayInTimeZone(this.calendar()?.calendar.timeZoneId));
  /** Source, reference and source date (WO-2026-12 F-5). */
  actionSource: ActionSourceForm = emptyActionSourceForm();
  assigneeDropdownOpen = false;
  assigneeSearchTerm   = '';
  allUsers:      AssignableUser[] = [];
  allWorkspaces: WorkspaceList[]  = [];

  constructor() {
    effect(() => {
      if (this.opened()) untracked(() => this.start());
    });
  }

  private start(): void {
    this.actionForm = this.emptyActionForm();
    this.actionSource = emptyActionSourceForm();
    this.formWorkspaceId.set('');
    this.allUsers = [];
    this.assigneeDropdownOpen = false;
    this.assigneeSearchTerm = '';
    this.workspaceSvc.getWorkspaces()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: r => { this.allWorkspaces = r.data ?? []; this.cdr.markForCheck(); } });
    afterNextRender(() => this.firstField()?.nativeElement.focus(), { injector: this.injector });
    this.cdr.markForCheck();
  }

  close(): void {
    this.launcher.close();
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.opened() && !this.actionSaving) this.close();
  }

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

  onWorkspaceChange(workspaceId: string): void {
    this.formWorkspaceId.set(workspaceId ?? '');
    if (!workspaceId) {
      this.allUsers = [];
      this.actionForm.assigneeIds = [];
      this.cdr.markForCheck();
      return;
    }
    this.workspaceSvc.getAssignableUsers(workspaceId)
      .pipe(takeUntilDestroyed(this.destroyRef))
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
    const sourceProblem = actionSourceProblem(this.actionSource, this.today());
    if (sourceProblem) {
      this.toastSvc.error(sourceProblem);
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
      ...actionSourceCreate(this.actionSource),   // WO-2026-12 F-5
    };

    this.actionSvc.create(payload).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.actionSaving = false;
        this.close();
        this.toastSvc.success('Action item created.');
        this.created.emit();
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
