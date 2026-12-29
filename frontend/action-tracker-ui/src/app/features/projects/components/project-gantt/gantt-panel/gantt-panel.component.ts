import { isInWorkspaceList } from '../../../../../shared/utils/workspace-list-access.util';
import {
  AfterViewInit, ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, input,
  output, signal, viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { Observable } from 'rxjs';

import { ActionItem, ActionStatus } from '../../../../../core/models/action-item.model';
import { ApiResponse } from '../../../../../core/models/api-response.model';
import { ActionItemService } from '../../../../../core/services/action-item.service';
import { showErrorHere } from '../../../../../core/http/server-reason';
import { MilestoneService } from '../../../services/milestone.service';
import { MilestoneResponse } from '../../../models/milestone.models';
import { ProjectResponse } from '../../../models/project.models';
import { PersonOption } from '../../../../../models/project-people.model';
import { WorkspaceCalendarRules } from '../../../../../services/workspace-calendar.service';
import { PermissionStateService } from '../../../../permissions/services/permission-state.service';
import { MilestoneFormComponent } from '../../milestone-form/milestone-form.component';
import { GanttItemFormComponent } from '../gantt-item-form/gantt-item-form.component';
import { SubItemsSectionComponent } from '../../../../actions/action-detail/sub-items-section/sub-items-section.component';
import { ActionUpdatesSectionComponent } from '../../../../actions/action-detail/action-updates-section/action-updates-section.component';
import { DocumentsSectionComponent } from '../../../../../shared/components/documents-section/documents-section.component';
import { TagInputComponent } from '../../../../../shared/components/tag-input/tag-input.component';
import { DateChangeRequestDialogComponent } from '../../../../../shared/components/date-change-request-dialog/date-change-request-dialog.component';
import { GanttPanelTarget } from '../gantt.model';

export type GanttPanelTab = 'details' | 'subitems' | 'tags' | 'updates' | 'files';

/** What a save produced (the Gantt reloads and returns focus to it). */
export interface GanttPanelSaved {
  kind: 'milestone' | 'item';
  id: string;
  created: boolean;
}

/**
 * The right-hand details panel of the Gantt (WO-2026-11 P-3): opens after a drop or a drag
 * with the new values filled in, and on any bar for editing. Nothing is saved until **Save**,
 * which sends one request (POST, or the PUT with the form's payload). A milestone shows the
 * milestone form (MilestoneFormComponent, shared with the List view); an action item the panel's
 * item form plus tabs for its sub-items, tags, action updates and files (the existing sections,
 * which save their own changes as they do on the action page; disabled until a new item is saved).
 * The server's reason for a refused save shows here (`showErrorHere`). Every control follows a
 * server flag: milestones `canManageItems` / `plannedDatesFrozen` of the project; items `canEdit`,
 * `canWork`, `plannedDatesFrozen`, `canRequestDateChange`, plus the permission policies.
 * A non-modal dialog: focus moves in on open; Esc asks the Gantt to close it.
 */
@Component({
  selector: 'app-gantt-panel',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink, MilestoneFormComponent, GanttItemFormComponent, SubItemsSectionComponent, ActionUpdatesSectionComponent,
    DocumentsSectionComponent, TagInputComponent, DateChangeRequestDialogComponent,
  ],
  templateUrl: './gantt-panel.component.html',
  styleUrl: './gantt-panel.component.scss',
})
export class GanttPanelComponent implements AfterViewInit {
  private readonly milestoneSvc = inject(MilestoneService);
  private readonly actionSvc = inject(ActionItemService);
  private readonly permState = inject(PermissionStateService);
  private readonly injector = inject(Injector);

  readonly target = input.required<GanttPanelTarget>();
  readonly project = input.required<ProjectResponse>();
  readonly milestones = input<MilestoneResponse[]>([]);
  readonly calendar = input<WorkspaceCalendarRules | null>(null);
  readonly assignableUsers = input<PersonOption[] | null>(null);

  /** Esc / the close button: the Gantt decides (it asks first when there are unsaved changes). */
  readonly closeRequested = output<void>();
  /** Cancel: discard the changes and put the bar back (no question — that is what Cancel means). */
  readonly cancelled = output<void>();
  readonly saved = output<GanttPanelSaved>();
  /** The planned dates as they are typed (the Gantt redraws the bar). */
  readonly datesChange = output<{ start: string | null; due: string }>();
  /** A date-change request was sent (the item's flags change). */
  readonly requestSent = output<void>();

  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');
  private readonly root = viewChild<ElementRef<HTMLElement>>('root');
  readonly milestoneForm = viewChild(MilestoneFormComponent);
  readonly itemForm = viewChild(GanttItemFormComponent);

  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly triedSave = signal(false);
  readonly tab = signal<GanttPanelTab>('details');
  /** Tabs opened once stay alive (their sections load once and keep their state). */
  readonly visited = signal<ReadonlySet<GanttPanelTab>>(new Set(['details']));
  readonly showDateRequest = signal(false);

  private readonly permissions = toSignal(this.permState.permissions$, { initialValue: [] });
  private can(area: string, action: string): boolean {
    this.permissions();
    return this.permState.hasPermission(area, action);
  }

  readonly isItem = computed(() => this.target().kind === 'item');
  readonly item = computed<ActionItem | null>(() => this.target().item ?? null);
  readonly creating = computed(() => this.target().kind === 'milestone' ? !this.target().milestone : !this.target().item);

  readonly title = computed(() => {
    const t = this.target();
    if (t.kind === 'milestone') return t.milestone ? t.milestone.name : 'New milestone';
    return t.item ? t.item.title : 'New action item';
  });
  readonly code = computed(() => this.target().milestone?.milestoneCode ?? this.target().item?.actionId ?? null);
  readonly recordLink = computed(() => {
    const t = this.target();
    if (t.milestone) return ['/projects', this.project().id, 'milestones', t.milestone.id];
    if (t.item) return ['/actions', t.item.id, 'view'];
    return null;
  });

  private readonly itemDone = computed(() => this.item()?.statusCode === ActionStatus.Done);

  /** Milestones: the project's `canManageItems` (the PUT's own rule, no permission); a new one also `Milestones.Create`. */
  readonly canChangeMilestone = computed(() =>
    !!this.project().canManageItems && (!this.creating() || this.can('Milestones', 'Create')));

  /** Item fields: new — `canManageItems` + `ActionItems.Create`; existing — `canEdit` + `ActionItems.Edit`, not Done (A-1). */
  readonly canEditItemFields = computed(() => {
    const ai = this.item();
    if (!ai) return !!this.project().canManageItems && this.can('ActionItems', 'Create');
    return ai.canEdit !== false && !this.itemDone() && this.can('ActionItems', 'Edit');
  });

  /** Actual dates (A-1): what the action page offers — the edit drawer, or a Done item's own editor (`canWork`). */
  readonly canEditItemActual = computed(() => {
    const ai = this.item();
    if (!ai || !this.can('ActionItems', 'Edit')) return false;
    return this.itemDone() ? ai.canWork !== false : ai.canEdit !== false;
  });

  readonly canSave = computed(() => this.isItem()
    ? this.canEditItemFields() || this.canEditItemActual()
    : this.canChangeMilestone());

  /** P-4b: frozen for this caller, but a request would be accepted. */
  readonly canRequestDates = computed(() => {
    const ai = this.item();
    return !!ai && !!ai.plannedDatesFrozen && !!ai.canRequestDateChange && this.can('ActionItems', 'Edit');
  });

  readonly readOnlyNote = computed(() => {
    if (this.canSave()) return null;
    if (this.isItem()) return this.project().itemsLockedReason ?? 'You can read this action item but not change it.';
    return this.project().itemsLockedReason ?? "Only the project's managers can change its milestones.";
  });

  // ── Tabs (action items) ─────────────────────────────────
  readonly tabs: { id: GanttPanelTab; label: string }[] = [
    { id: 'details', label: 'Details' },
    { id: 'subitems', label: 'Sub-items' },
    { id: 'tags', label: 'Tags' },
    { id: 'updates', label: 'Updates' },
    { id: 'files', label: 'Files' },
  ];

  /** Sub-items, updates and files belong to a saved item. */
  tabDisabled(id: GanttPanelTab): boolean {
    return this.creating() && (id === 'subitems' || id === 'updates' || id === 'files');
  }

  selectTab(id: GanttPanelTab, focus = false): void {
    if (this.tabDisabled(id)) return;
    this.tab.set(id);
    this.visited.update(v => new Set([...v, id]));
    if (focus) afterNextRender(() => document.getElementById(this.tabId(id))?.focus(), { injector: this.injector });
  }

  onTabKey(event: KeyboardEvent, id: GanttPanelTab): void {
    const enabled = this.tabs.filter(t => !this.tabDisabled(t.id)).map(t => t.id);
    const i = enabled.indexOf(id);
    let next: GanttPanelTab | null = null;
    if (event.key === 'ArrowRight') next = enabled[(i + 1) % enabled.length];
    else if (event.key === 'ArrowLeft') next = enabled[(i - 1 + enabled.length) % enabled.length];
    else if (event.key === 'Home') next = enabled[0];
    else if (event.key === 'End') next = enabled[enabled.length - 1];
    if (next) { event.preventDefault(); this.selectTab(next, true); }
  }

  tabId(id: GanttPanelTab): string { return `gp-tab-${id}`; }
  panelId(id: GanttPanelTab): string { return `gp-panel-${id}`; }

  // ── Item tabs' bindings (the action page's rules) ───────
  readonly viaProjectRole = computed(() => !!this.item()?.viaProjectRole || this.project().canOpenWorkspace === false);
  /** WO-2026-16 SW-2b: tag suggestions come from the workspace, for callers who have it in their list. */
  readonly tagWorkspaceId = computed(() =>
    this.viaProjectRole() || !isInWorkspaceList(this.project()) ? null : this.project().workspaceId);
  readonly tagsLockedNote = computed(() => {
    if (this.itemDone()) return 'Tags cannot be changed on a completed action item.';
    if (this.viaProjectRole()) return 'Through your project role the tags are read-only.';
    if (!this.canEditItemFields()) return 'You cannot change this action item.';
    return null;
  });
  readonly itemFilesLockedNote = computed(() => {
    const ai = this.item();
    if (!ai || (ai.statusCode !== ActionStatus.Done && ai.statusCode !== ActionStatus.Cancelled)) return null;
    const label = ai.statusCode === ActionStatus.Done ? 'Done' : 'Cancelled';
    return `This action item is ${label}, so files can no longer be added or removed here. You can still add files through an action update.`;
  });
  readonly canUploadItemFiles = computed(() =>
    !this.itemFilesLockedNote() && this.item()?.canWork !== false && this.can('ActionItems', 'Edit'));

  ngAfterViewInit(): void {
    afterNextRender(() => this.heading()?.nativeElement.focus(), { injector: this.injector });
  }

  focusHeading(): void {
    this.heading()?.nativeElement.focus();
  }

  isDirty(): boolean {
    if (this.target().fromDrag) return true;
    return this.isItem() ? !!this.itemForm()?.isDirty() : !!this.milestoneForm()?.isDirty();
  }

  onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Escape' && !this.showDateRequest()) {
      event.stopPropagation();
      this.closeRequested.emit();
    }
  }

  save(): void {
    this.triedSave.set(true);
    this.error.set(null);
    if (!this.canSave() || this.saving()) return;
    const t = this.target();
    const projectId = this.project().id;
    let request: Observable<ApiResponse<{ id: string }>>;

    if (t.kind === 'milestone') {
      const form = this.milestoneForm();
      if (!form) return;
      const problem = form.problem();
      if (problem) { this.showProblem(problem); return; }
      request = (t.milestone
        ? this.milestoneSvc.update(projectId, t.milestone.id, form.updatePayload())
        : this.milestoneSvc.create(projectId, form.createPayload())) as Observable<ApiResponse<{ id: string }>>;
    } else {
      const form = this.itemForm();
      if (!form) return;
      const problem = form.problem();
      if (problem) { this.showProblem(problem); return; }
      if (t.item) {
        const patch = form.updatePayload();
        if (Object.keys(patch).length === 0) { this.closeRequested.emit(); return; }
        request = this.actionSvc.update(t.item.id, patch) as Observable<ApiResponse<{ id: string }>>;
      } else {
        request = this.actionSvc.create(form.createPayload()) as Observable<ApiResponse<{ id: string }>>;
      }
    }

    this.saving.set(true);
    request.subscribe({
      next: res => {
        this.saving.set(false);
        const id = res?.data?.id ?? t.milestone?.id ?? t.item?.id ?? '';
        this.saved.emit({ kind: t.kind, id, created: !t.milestone && !t.item });
      },
      error: err => {
        this.saving.set(false);
        // The server's reason in the panel (the interceptor's toast stays away).
        this.showProblem(showErrorHere(err) ?? 'The changes could not be saved. Please try again.');
      },
    });
  }

  private showProblem(text: string): void {
    this.tab.set('details');
    this.error.set(text);
    afterNextRender(() => this.root()?.nativeElement.querySelector<HTMLElement>('.gp-error')?.focus(), { injector: this.injector });
  }

  onDatesChange(dates: { start: string | null; due: string }): void {
    this.datesChange.emit(dates);
  }

  onRequestSent(): void {
    this.requestSent.emit();
  }

  /** Focus stays inside while tabbing (a dialog), wrapping at either end. */
  onTab(event: KeyboardEvent): void {
    if (event.key !== 'Tab') return;
    const root = this.root()?.nativeElement;
    if (!root) return;
    const focusable = Array.from(root.querySelectorAll<HTMLElement>(
      'a[href], button:not([disabled]), input:not([disabled]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])'))
      .filter(el => el.offsetParent !== null);
    if (focusable.length === 0) return;
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    if (event.shiftKey && (document.activeElement === first || document.activeElement === this.heading()?.nativeElement)) {
      event.preventDefault(); last.focus();
    } else if (!event.shiftKey && document.activeElement === last) {
      event.preventDefault(); first.focus();
    }
  }
}
