import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild,
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';

import { showErrorHere } from '../../../core/http/server-reason';
import { ToastService } from '../../../core/services/toast.service';
import { DashboardDetail, WidgetCatalogItem } from '../../../models/dashboard-admin.model';
import { PersonOption } from '../../../models/project-people.model';
import { DashboardAdminService } from '../../../services/dashboard-admin.service';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
import { PersonPickerComponent } from '../../../shared/components/person-picker/person-picker.component';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { AdminBreadcrumbComponent } from '../components/shared/admin-breadcrumb/admin-breadcrumb.component';
import { BuilderLookups } from './builder-lookups';
import { BuilderPreviewComponent } from './builder-preview.component';
import {
  DashboardDraft, DraftTarget, DraftWidget, MAX_DESCRIPTION, MAX_NAME, VERSION_CONFLICT, changedParts, descriptionProblem, draftFrom,
  draftProblem, isDirty, nameProblem, saveBody, withContext, withDashboardLinks, withOfficeWorkspace,
} from './dashboard-draft';
import { DashboardDrillTargets, DashboardFilterBar, DashboardPaperSizeName, DashboardParameterName } from '../../../models/dashboard-widget.model';
import { LayoutEditorComponent } from './layout-editor.component';
import { TargetPickerComponent } from './target-picker.component';
import { LeaveGuarded } from './unsaved-changes.guard';
import { UserGroupsDrawerComponent } from './user-groups-drawer.component';
import { WidgetSettingsDrawerComponent } from './widget-settings-drawer.component';

/** Why a part is read-only (shown where it applies). */
export const LOCKED = {
  system: 'This is a system dashboard: its details, widgets and workspaces cannot change — only who it is assigned to. Clone it to make a version you can edit.',
  edit: 'Changing the details, layout, widget settings and workspaces needs the DashboardManagement.Edit permission.',
  assign: 'Changing who sees the dashboard or a widget needs the DashboardManagement.Assign permission.',
  view: 'You can look at this dashboard; changing it needs the DashboardManagement.Edit or Assign permission.',
} as const;

type Pending = 'leave' | 'discard';

/** One choice of a drill-target select (WO-2026-12 F-8). */
export interface DrillTargetOption {
  id: string;
  label: string;
}

/** The four drill targets, as the builder names them, with what "none" means for each. */
export const DRILL_TARGETS: readonly { key: keyof DashboardDrillTargets; label: string; none: string; hint: string }[] = [
  { key: 'department', label: 'A department opens', none: 'This dashboard, filtered to it',
    hint: 'Where a click on a department leads. Viewers who do not have the dashboard chosen get this one, filtered.' },
  { key: 'project', label: 'A project opens', none: "The project's page",
    hint: "Where a click on a project leads. Viewers who do not have the dashboard chosen get the project's page." },
  { key: 'tracker', label: 'Open tracker', none: 'No button',
    hint: 'The "Open tracker" button, for viewers who have the dashboard chosen.' },
  { key: 'roadmap', label: 'Open roadmap', none: 'No button',
    hint: 'The "Open roadmap" button, for viewers who have the dashboard chosen.' },
];

/** The filter-bar switches, in the bar's order. */
export const FILTER_SWITCHES: readonly { key: keyof DashboardFilterBar; label: string }[] = [
  { key: 'departments', label: 'Department tabs' },
  { key: 'projectType', label: 'Type' },
  { key: 'rag', label: 'RAG' },
  { key: 'period', label: 'Period' },
];

/**
 * Dashboards Management → the builder (`/admin/dashboards/:id`, WO-2026-11 D-4). Everything — details, audience,
 * workspaces, layout, each widget's settings, narrowing, audience and visibility — is a local draft until **Save**,
 * which sends it in one request (`PUT /api/admin/dashboards/{id}/definition`): the server saves all of it or
 * nothing, and refuses a save built on an older version. Controls follow what the server would accept for this
 * administrator: Edit for details / layout / workspaces, Assign for audiences, and a system dashboard takes only its
 * assignments. Leaving with unsaved changes asks first. "Manage groups" saves at once (groups are shared).
 */
@Component({
  selector: 'app-dashboard-builder',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink, AdminBreadcrumbComponent, PageHeaderComponent, ConfirmDialogComponent, PersonPickerComponent, TargetPickerComponent,
    LayoutEditorComponent, WidgetSettingsDrawerComponent, UserGroupsDrawerComponent, BuilderPreviewComponent,
  ],
  providers: [BuilderLookups],
  templateUrl: './dashboard-builder.component.html',
  styleUrl: './dashboard-builder.component.scss',
  host: { '(window:beforeunload)': 'onBeforeUnload($event)' },
})
export class DashboardBuilderComponent implements LeaveGuarded {
  private readonly api = inject(DashboardAdminService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly permissionState = inject(PermissionStateService);
  readonly lookups = inject(BuilderLookups);

  private readonly confirm = viewChild.required<ConfirmDialogComponent>('confirmDialog');

  // ── Rights ──────────────────────────────────────────────
  private readonly perms = toSignal(this.permissionState.permissions$, { initialValue: [] });
  readonly can = computed(() => {
    this.perms();
    const has = (a: string) => this.permissionState.hasPermission('DashboardManagement', a);
    return { edit: has('Edit'), assign: has('Assign'), create: has('Create') };
  });

  // ── The dashboard and the draft ─────────────────────────
  readonly id = signal('');
  readonly detail = signal<DashboardDetail | null>(null);
  readonly loadError = signal<string | null>(null);
  private readonly original = signal<DashboardDraft | null>(null);
  readonly draft = signal<DashboardDraft | null>(null);

  readonly isSystem = computed(() => this.detail()?.isSystem ?? false);
  /** Details, layout and workspaces (Edit; never on a system dashboard). */
  readonly canShape = computed(() => this.can().edit && !this.isSystem());
  /** Widget audiences (Assign; never on a system dashboard). */
  readonly canAudience = computed(() => this.can().assign && !this.isSystem());
  readonly canSaveAnything = computed(() => this.can().edit || this.can().assign);
  readonly shapeNote = computed(() => this.isSystem() ? LOCKED.system : this.can().edit ? null : LOCKED.edit);
  readonly audienceNote = computed(() => this.can().assign ? (this.isSystem() ? LOCKED.system : null) : LOCKED.assign);

  readonly dirty = computed(() => {
    const original = this.original();
    const draft = this.draft();
    return !!original && !!draft && isDirty(original, draft);
  });
  readonly changes = computed(() => {
    const original = this.original();
    const draft = this.draft();
    return original && draft ? changedParts(original, draft) : { edit: false, assign: false };
  });

  readonly nameError = computed(() => this.draft() ? nameProblem(this.draft()!.name) : null);
  readonly descriptionError = computed(() => this.draft() ? descriptionProblem(this.draft()!.description) : null);
  readonly maxName = MAX_NAME;
  readonly maxDescription = MAX_DESCRIPTION;

  // ── View ────────────────────────────────────────────────
  readonly view = signal<'build' | 'preview'>('build');

  // ── Saving ──────────────────────────────────────────────
  readonly saving = signal(false);
  readonly saveError = signal<{ text: string; reload: boolean; check: boolean } | null>(null);
  readonly notice = signal<string | null>(null);
  readonly status = signal('');

  // ── Drawers ─────────────────────────────────────────────
  readonly settingsOf = signal<string | null>(null);
  private settingsTrigger: HTMLElement | null = null;
  readonly groupsOpen = signal(false);
  private groupsTrigger: HTMLElement | null = null;

  private pending: Pending | null = null;
  private leaveAnswer: ((leave: boolean) => void) | null = null;
  readonly confirmTitle = signal('Leave without saving?');
  readonly confirmMessage = signal('');
  readonly confirmLabel = signal('Leave');

  // ── Workspaces ──────────────────────────────────────────
  /** Titles by id (lower case): the dashboard's, its widgets' and every workspace this administrator can see. */
  readonly workspaceNames = computed<ReadonlyMap<string, string>>(() => {
    const names = new Map<string, string>();
    for (const w of this.lookups.workspaces() ?? []) names.set(w.userId.toLowerCase(), w.fullName);
    const d = this.detail();
    for (const w of [...(d?.workspaces ?? []), ...(d?.widgets ?? []).flatMap(x => x.workspaces)])
      names.set(w.workspaceId.toLowerCase(), w.isActive ? w.title : `${w.title} (archived)`);
    return names;
  });

  readonly linkedPeople = computed<PersonOption[]>(() =>
    (this.draft()?.workspaceIds ?? []).map(id => ({ userId: id, fullName: this.workspaceNames().get(id.toLowerCase()) ?? 'Workspace' })));

  /** What a widget can be narrowed to: the dashboard's workspaces, or every workspace when it has none. */
  readonly widgetWorkspaceOptions = computed<PersonOption[] | null>(() => {
    const links = this.draft()?.workspaceIds ?? [];
    return links.length ? this.linkedPeople() : this.lookups.workspaces();
  });

  /**
   * WO-2026-12 F-6: what the office workspace can be — the active workspaces this administrator sees (the server's
   * rule), plus the current pin when it is not among them (archived since).
   */
  readonly officeOptions = computed<{ id: string; title: string }[]>(() => {
    const list = (this.lookups.workspaces() ?? []).map(w => ({ id: w.userId, title: w.fullName }));
    const office = this.draft()?.office;
    if (office?.id && !office.hidden && !list.some(o => o.id.toLowerCase() === office.id!.toLowerCase()))
      list.unshift({ id: office.id, title: this.workspaceNames().get(office.id.toLowerCase()) ?? office.title ?? 'Current workspace' });
    return list;
  });

  readonly catalogByKey = computed(() => new Map((this.lookups.catalog() ?? []).map(i => [i.key as string, i])));

  // ── Context settings (WO-2026-12 F-8) ───────────────────
  readonly drillTargets = DRILL_TARGETS;
  readonly filterSwitches = FILTER_SWITCHES;

  /**
   * What a drill target can be: every live dashboard (this one named so), and a stored target that is deleted or
   * gone — kept by the server until another is chosen, so it stays chosen here.
   */
  readonly targetOptions = computed<DrillTargetOption[]>(() => {
    const list = this.lookups.dashboards() ?? [];
    const self = this.detail()?.id.toLowerCase();
    return list.filter(d => !d.isDeleted)
      .map(d => ({ id: d.id.toLowerCase(), label: d.id.toLowerCase() === self ? `${d.name} (this dashboard)` : d.isActive ? d.name : `${d.name} (switched off)` }))
      .sort((a, b) => a.label.localeCompare(b.label, undefined, { sensitivity: 'base' }));
  });

  /** A stored target that is not a live dashboard any more, by key: what to call it. */
  readonly deadTargets = computed<Partial<Record<keyof DashboardDrillTargets, DrillTargetOption>>>(() => {
    const list = this.lookups.dashboards();
    const draft = this.draft();
    if (!list || !draft) return {};
    const live = new Set(this.targetOptions().map(o => o.id));
    const dead: Partial<Record<keyof DashboardDrillTargets, DrillTargetOption>> = {};
    for (const { key } of DRILL_TARGETS) {
      const id = draft.context.drillTargets[key];
      if (!id || live.has(id)) continue;
      const deleted = list.find(d => d.id.toLowerCase() === id);
      dead[key] = { id, label: deleted ? `${deleted.name} (deleted)` : 'A dashboard that no longer exists' };
    }
    return dead;
  });

  readonly settingsWidget = computed(() => {
    const uid = this.settingsOf();
    const draft = this.draft();
    if (!uid || !draft) return null;
    const index = draft.widgets.findIndex(w => w.uid === uid);
    return index < 0 ? null : { widget: draft.widgets[index], position: index + 1 };
  });

  constructor() {
    this.lookups.load();
    this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      const id = params.get('id') ?? '';
      this.id.set(id);
      this.load();
    });
  }

  // ── Loading ─────────────────────────────────────────────
  load(): void {
    this.loadError.set(null);
    this.api.get(this.id()).subscribe({
      next: detail => this.adopt(detail),
      error: err => this.loadError.set(showErrorHere(err) ?? 'The dashboard could not be loaded.'),
    });
  }

  /** The server's version becomes both what was loaded and what is edited. */
  private adopt(detail: DashboardDetail): void {
    this.detail.set(detail);
    const draft = draftFrom(detail);
    this.original.set(draft);
    this.draft.set(draft);
  }

  // ── Editing ─────────────────────────────────────────────
  patch(change: Partial<DashboardDraft>): void {
    const draft = this.draft();
    if (draft) this.draft.set({ ...draft, ...change });
  }

  setAssignments(targets: DraftTarget[]): void {
    this.patch({ assignments: targets });
  }

  setLinks(people: PersonOption[]): void {
    const draft = this.draft();
    if (!draft) return;
    const { draft: next, narrowed } = withDashboardLinks(draft, people.map(p => p.userId));
    this.draft.set(next);
    this.notice.set(narrowed.length
      ? `${narrowed.length} widget${narrowed.length === 1 ? '' : 's'} lost a narrowing to a workspace the dashboard is no longer limited to.`
      : null);
  }

  /** WO-2026-12 F-8: a filter-bar switch. */
  setFilterSwitch(key: keyof DashboardFilterBar, on: boolean): void {
    const draft = this.draft();
    if (draft) this.draft.set(withContext(draft, { filterBar: { [key]: on } }));
  }

  /** WO-2026-12 F-8: the parameter the dashboard must be opened with. */
  setRequires(requires: DashboardParameterName): void {
    const draft = this.draft();
    if (draft) this.draft.set(withContext(draft, { requires }));
  }

  /** WO-2026-12 F-8: a drill target ('' = none). */
  setDrillTarget(key: keyof DashboardDrillTargets, id: string): void {
    const draft = this.draft();
    if (draft) this.draft.set(withContext(draft, { drillTargets: { [key]: id || null } }));
  }

  /** WO-2026-12 F-8: the paper it prints on. */
  setPaper(paperSize: DashboardPaperSizeName): void {
    const draft = this.draft();
    if (draft) this.draft.set(withContext(draft, { paperSize }));
  }

  /** WO-2026-12 F-6: pin the dashboard to an office workspace ('' = none). */
  setOffice(id: string): void {
    const draft = this.draft();
    if (!draft || draft.office.hidden) return;
    const option = this.officeOptions().find(o => o.id === id);
    this.draft.set(withOfficeWorkspace(draft, id || null, option?.title ?? null));
  }

  openSettings(event: { uid: string; trigger: HTMLElement | null }): void {
    this.settingsTrigger = event.trigger;
    this.settingsOf.set(event.uid);
  }

  applySettings(widget: DraftWidget): void {
    const draft = this.draft();
    if (draft) this.draft.set({ ...draft, widgets: draft.widgets.map(w => w.uid === widget.uid ? widget : w) });
    this.closeSettings();
    this.status.set('Widget settings applied. Save to keep them.');
  }

  closeSettings(): void {
    this.settingsOf.set(null);
    const trigger = this.settingsTrigger;
    afterNextRender(() => trigger?.isConnected && trigger.focus(), { injector: this.injector });
  }

  openGroups(trigger: EventTarget | null): void {
    this.groupsTrigger = trigger as HTMLElement | null;
    this.groupsOpen.set(true);
  }

  closeGroups(): void {
    this.groupsOpen.set(false);
    const trigger = this.groupsTrigger;
    afterNextRender(() => trigger?.focus(), { injector: this.injector });
  }

  // ── Saving ──────────────────────────────────────────────
  save(): void {
    const draft = this.draft();
    const detail = this.detail();
    if (!draft || !detail || this.saving() || !this.dirty()) return;
    this.notice.set(null);
    const problem = draftProblem(draft);
    if (problem) {
      this.saveError.set({ text: `Not saved yet: ${problem}`, reload: false, check: false });
      this.focusAlert();
      return;
    }
    this.saving.set(true);
    this.saveError.set(null);
    this.api.saveDefinition(detail.id, saveBody(draft, detail.version)).subscribe({
      next: saved => {
        this.saving.set(false);
        this.adopt(saved);
        this.status.set('Saved.');
        this.toast.success('Dashboard saved.');
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        if (err.status === 0 || err.status >= 500) {
          showErrorHere(err);
          this.checkSaved(draft, detail.version);
          return;
        }
        const reason = showErrorHere(err) ?? 'The dashboard could not be saved.';
        this.saveError.set({ text: `Nothing was saved. ${reason}`, reload: err.status === 409 && reason.startsWith(VERSION_CONFLICT), check: false });
        this.focusAlert();
      },
    });
  }

  /**
   * The answer did not arrive (connection lost, server error): the save may or may not have been applied — it is
   * all or nothing either way. Read the dashboard again and say which.
   */
  checkSaved(draft = this.draft(), version = this.detail()?.version): void {
    if (!draft || !version) return;
    this.saving.set(true);
    this.api.get(this.id()).subscribe({
      next: fresh => {
        this.saving.set(false);
        if (fresh.version === version) {
          this.saveError.set({ text: 'Nothing was saved: the request failed before the server could save it. Your changes are still here — save again.', reload: false, check: false });
        } else if (!isDirty(draftFrom(fresh), draft)) {
          this.adopt(fresh);
          this.saveError.set(null);
          this.notice.set('Saved. The answer was lost on the way, so the dashboard was read again: it holds your changes.');
          this.focusAlert('.db-notice');
          return;
        } else {
          this.saveError.set({ text: 'The dashboard was changed by someone else meanwhile, and not to your changes. Your changes are still on this page but not saved; reload to see the saved version.', reload: true, check: false });
        }
        this.focusAlert();
      },
      error: err => {
        this.saving.set(false);
        showErrorHere(err);
        this.saveError.set({ text: 'Could not tell whether the save went through: the server cannot be reached. Your changes are still here.', reload: false, check: true });
        this.focusAlert();
      },
    });
  }

  reloadSaved(): void {
    this.saveError.set(null);
    this.load();
  }

  clone(): void {
    const detail = this.detail();
    if (!detail || this.dirty()) return;
    this.api.clone(detail.id).subscribe({
      next: copy => {
        this.toast.success(`Copied as "${copy.name}". It is assigned to nobody yet.`);
        this.router.navigate(['/admin/dashboards', copy.id]);
      },
      error: err => {
        this.saveError.set({ text: `The dashboard could not be cloned. ${showErrorHere(err) ?? ''}`.trim(), reload: false, check: false });
        this.focusAlert();
      },
    });
  }

  // ── Discard / leave ─────────────────────────────────────
  askDiscard(): void {
    this.pending = 'discard';
    this.confirmTitle.set('Discard changes?');
    this.confirmMessage.set('Your changes to this dashboard since it was last saved will be lost.');
    this.confirmLabel.set('Discard changes');
    this.confirm().open();
  }

  /** The route guard asks before leaving with unsaved changes. */
  canLeave(): boolean | Promise<boolean> {
    if (!this.dirty()) return true;
    this.pending = 'leave';
    this.confirmTitle.set('Leave without saving?');
    this.confirmMessage.set('Your changes to this dashboard are not saved and will be lost.');
    this.confirmLabel.set('Leave without saving');
    this.confirm().open();
    return new Promise<boolean>(resolve => this.leaveAnswer = resolve);
  }

  confirmed(yes: boolean): void {
    const pending = this.pending;
    this.pending = null;
    if (pending === 'leave') {
      this.leaveAnswer?.(yes);
      this.leaveAnswer = null;
      return;
    }
    if (pending === 'discard' && yes) {
      this.draft.set(this.original());
      this.saveError.set(null);
      this.notice.set(null);
      this.status.set('Changes discarded.');
    }
  }

  onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.dirty()) {
      event.preventDefault();
      event.returnValue = '';
    }
  }

  private focusAlert(selector = '.db-alert'): void {
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus(), { injector: this.injector });
  }

  catalogEntry(key: string): WidgetCatalogItem | null {
    return this.catalogByKey().get(key) ?? null;
  }
}
