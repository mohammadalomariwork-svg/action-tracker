import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, effect, inject, linkedSignal, signal, untracked,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, ParamMap, Router, RouterLink, convertToParamMap } from '@angular/router';
import { Subscription } from 'rxjs';

import { showErrorHere } from '../../../core/http/server-reason';
import { AuthUser } from '../../../core/models/auth.models';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { HasPermissionDirective } from '../../../shared/directives/has-permission.directive';
import {
  DashboardContextValues, DashboardData, DashboardDataOptions, DashboardView, DashboardViewWidget, WidgetState,
} from '../../../models/dashboard-widget.model';
import { DashboardWidgetService } from '../../../services/dashboard-widget.service';
import { BreadcrumbComponent, BreadcrumbItem } from '../../../shared/components/breadcrumb/breadcrumb.component';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { NewActionButtonComponent } from '../new-action/new-action-button.component';
import { NewActionDrawerComponent } from '../new-action/new-action-drawer.component';
import { NewActionLauncher } from '../new-action/new-action-launcher';
import { DashTabsComponent } from '../shared/dash-tabs.component';
import { movedSentence } from '../shared/arrange.util';
import { dashboardIcon } from '../shared/dashboard-icon';
import { DrilldownPanelComponent } from '../shared/drilldown-panel.component';
import { DrilldownRequest, WidgetDrill } from '../shared/drilldown.model';
import { dayWords, periodLabel } from '../../../shared/utils/dashboard-context.util';
import {
  AddressChange, DashboardAddress, addressParams, dashboardBreadcrumb, namesWorkspace, rawParams, readAddress, sameParams, usesContext,
  withDepartment, withFilter, withProject, withWorkspace,
} from './dashboard-address';
import { ArrangeMove, DashboardBodyComponent } from './dashboard-body.component';
import { DashboardFilterBarComponent } from './dashboard-filter-bar.component';
import { DashboardNavigator } from './dashboard-navigator';
import { DashboardPickerComponent, pickerKind } from './dashboard-picker.component';
import { DashboardPrint } from './dashboard-print';
import { DashboardWorkspaceMemory } from './dashboard-workspace-memory';
import { RoadmapScenarioStore, ScenarioAsk } from '../widgets/roadmap/roadmap-scenario.store';
import { plural } from '../widgets/portfolio/portfolio-parts';

const LOADING: WidgetState<unknown> = { data: null, loading: true, failed: false };
const FAILED: WidgetState<unknown> = { data: null, loading: false, failed: true };
const GUID = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

function greeting(): string {
  const h = new Date().getHours();
  if (h < 12) return 'Good morning';
  if (h < 17) return 'Good afternoon';
  return 'Good evening';
}

/**
 * Draws any dashboard assigned to the user from its definition (WO-2026-11 D-3). One
 * instance serves every dashboard address (dashboard.matcher.ts): `/dashboard` is the
 * user's first one, `/dashboard/:id` a given one, and the old `/dashboard/actions`,
 * `/projects`, `/strategy` lead to the matching standard dashboard.
 *
 * Two requests when a dashboard opens — the user's dashboards with their widgets, then
 * the data of every widget in one — and one when the tab, the year, the workspace or (F-8)
 * a context value changes. What is shown and what can be read is the server's decision: a
 * widget missing from the response is not drawn, and a chosen workspace or context value can
 * only narrow the figures.
 *
 * WO-2026-12 F-8: what the dashboard is shown for lives in its address (`?ws=&year=&dept=&project=&type=&rag=&period=`
 * and the client's own `root`), so reloading or sharing it restores the view — for another user with their own
 * figures. A value that is not one is left out of the address (and said); department, project and drills add a
 * history entry, the other filters replace it. The filter bar, the pickers, the breadcrumb, the drills between
 * dashboards and Print follow the dashboard's context settings.
 *
 * WO-2026-15 DB-1: the workspace is in the filter bar on every dashboard that offers one (a selector from two, the
 * name for one); `?workspaceId=` is read as `ws`. The choice is remembered per dashboard for the session
 * (`DashboardWorkspaceMemory`) and comes back when the dashboard is opened without one in its address; a workspace the
 * answer does not offer — unknown or hidden alike — is left out and forgotten. While the page offers a workspace, a
 * widget that does not follow it says so.
 *
 * WO-2026-15 DB-3 (Q8): Arrange lets the user put the widgets in their own order — dragged by a handle, or with Move
 * earlier / Move later — drawn in rows as they will be (`dashboardRows`), with the widgets' clicks off. Done saves once
 * (PUT …/my-layout), Cancel puts the order back, "Reset to the standard order" removes the user's own (DELETE). The
 * order is the server's answer, as everything else on the page; a new order loads no data again (the data are by
 * widget, not by place). Leaving the dashboard while arranging saves nothing. Not in the builder's preview or in print.
 *
 * WO-2026-12 W-7: the page holds the roadmap's scenario (`RoadmapScenarioStore`, provided here only — the builder's preview
 * has none): while it is on, the roadmap widgets show its answer instead of the live figures; a filter, the workspace or
 * Refresh works the moves out again on the new view; leaving the dashboard with moves asks first (`canLeave`, the route's
 * `dashboardLeaveGuard`, and the browser's own warning on reload or close). Nothing of it is saved. Arranging keeps it.
 */
@Component({
  selector: 'app-dashboard-view',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe, FormsModule, NgTemplateOutlet, RouterLink, BreadcrumbComponent, PageHeaderComponent, DashTabsComponent, DrilldownPanelComponent,
    NewActionButtonComponent, NewActionDrawerComponent, DashboardBodyComponent, DashboardFilterBarComponent, DashboardPickerComponent,
    HasPermissionDirective, ConfirmDialogComponent,
  ],
  providers: [NewActionLauncher, DashboardNavigator, DashboardPrint, RoadmapScenarioStore],
  templateUrl: './dashboard-view.component.html',
  styleUrl: './dashboard-view.component.scss',
  host: { '(window:beforeunload)': 'warnBeforeUnload($event)' },
})
export class DashboardViewComponent {
  private readonly api        = inject(DashboardWidgetService);
  private readonly router     = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector   = inject(Injector);
  private readonly host       = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly route      = inject(ActivatedRoute);
  readonly navigator          = inject(DashboardNavigator);
  private readonly printer    = inject(DashboardPrint);
  private readonly memory     = inject(DashboardWorkspaceMemory);
  private readonly toast      = inject(ToastService);
  readonly scenario           = inject(RoadmapScenarioStore);

  // ── Which dashboard ───────────────────────────────────
  private readonly address = toSignal(this.route.paramMap, { requireSync: true });
  private readonly query   = toSignal(this.route.queryParamMap, { requireSync: true });

  /** Every dashboard assigned to the user; null until loaded. */
  private readonly mine = signal<readonly DashboardView[] | null>(null);
  readonly listFailed   = signal<string | null>(null);

  /** A dashboard without a widget for the user has no tab and is never the first one. */
  readonly tabs = computed(() => (this.mine() ?? []).filter(d => d.widgets.length > 0));

  readonly dashboard = computed<DashboardView | null>(() => {
    const id  = this.address().get('id');
    const key = this.address().get('systemKey');
    if (id)  return this.mine()?.find(d => d.id === id.toLowerCase()) ?? null;
    if (key) return this.mine()?.find(d => d.systemKey === key) ?? null;
    return this.tabs()[0] ?? null;
  });

  /** What the page shows in place of, or around, the dashboard. */
  readonly page = computed(() => {
    if (!this.mine()) return this.listFailed() === null ? 'loading' : 'list-failed';
    const dashboard = this.dashboard();
    if (dashboard) return dashboard.widgets.length > 0 ? 'dashboard' : 'nothing-on-it';
    const named = this.address().has('id') || this.address().has('systemKey');
    return named ? 'not-found' : 'none';
  });

  readonly isOverview = computed(() => this.dashboard()?.systemKey === 'overview');
  readonly icon       = dashboardIcon;
  readonly breadcrumb = computed<BreadcrumbItem[]>(() => {
    const dashboard = this.dashboard();
    return dashboard ? dashboardBreadcrumb(dashboard, this.tabs(), this.values(), this.context()) : [{ label: 'Dashboard' }];
  });

  // ── Greeting (the standard Overview's header) ─────────
  private readonly user = toSignal(inject(AuthService).currentUser$, { initialValue: null as AuthUser | null });
  readonly greeting  = greeting();
  readonly today     = new Date();
  readonly firstName = computed(() => this.user()?.displayName?.split(' ')[0] || 'there');

  // ── The address (WO-2026-12 F-8) ──────────────────────
  private readonly thisYear = this.today.getFullYear();
  readonly years     = [this.thisYear - 2, this.thisYear - 1, this.thisYear, this.thisYear + 1];
  readonly takesYear = computed(() => !!this.dashboard()?.widgets.some(w => w.takesYear));

  /** The address as the page uses it: each value as the API takes it, and why any other was left out. */
  private readonly read = computed(() => {
    const dashboard = this.dashboard();
    return dashboard ? readAddress(this.remembered(this.query(), dashboard.id), dashboard, this.tabs(), this.years) : null;
  });
  readonly values = computed<DashboardAddress>(() => this.read()?.values ?? {});

  /** Values the page left out of the address, each with why; shown until the next change. */
  readonly addressNotes = linkedSignal<string | undefined, readonly string[]>({ source: () => this.dashboard()?.id, computation: () => [] });

  readonly year = computed(() => this.values().year ? Number(this.values().year) : this.thisYear);
  /** '' = all the workspaces the dashboard covers for the user. Starts over on another dashboard (its address has none). */
  readonly workspaceId = computed(() => this.values().ws ?? '');
  readonly workspaces  = computed(() => this.data()?.workspaces ?? []);
  /** DB-1: the page offers a workspace (chosen or named), so a widget that does not follow it says so. */
  readonly workspaceFilterShown = computed(() => this.workspaces().length > 0);

  readonly settings     = computed(() => this.dashboard()?.context ?? null);
  readonly usesContext  = computed(() => usesContext(this.settings()));

  private readonly options = computed<DashboardDataOptions>(() => {
    const v = this.values();
    return {
      year: this.takesYear() ? this.year() : undefined,
      workspaceId: v.ws,
      departmentId: v.dept, projectId: v.project, projectType: v.type, rag: v.rag, period: v.period,
    };
  });

  /** The context values the drawer's lists take (a portfolio widget's list is narrowed as its figure is). */
  readonly itemContext = computed<DashboardContextValues>(() => {
    const v = this.values();
    return { departmentId: v.dept, projectType: v.type, rag: v.rag, period: v.period };
  });

  // ── Data ──────────────────────────────────────────────
  private readonly data = linkedSignal<string | undefined, DashboardData | null>({ source: () => this.dashboard()?.id, computation: () => null });
  private readonly loading = signal(true);
  /** Set when the whole dashboard failed to load: the server's reason, or '' without one. */
  private readonly failed  = signal<string | null>(null);
  private readonly retrying = signal<ReadonlySet<string>>(new Set());
  private request: Subscription | null = null;

  /**
   * What the data is loaded for; a change loads it again. The widgets by id, not by place (WO-2026-15 DB-3): the data are
   * by widget, so a new order of the same widgets loads nothing again.
   */
  private readonly wanted = computed(() => {
    const dashboard = this.dashboard();
    return dashboard?.widgets.length
      ? JSON.stringify([dashboard.id, this.options(), dashboard.widgets.map(w => w.id).sort()])
      : null;
  });

  readonly states = computed<ReadonlyMap<string, WidgetState<unknown>>>(() => {
    const loaded = new Map((this.data()?.widgets ?? []).map(w => [w.widgetId, w]));
    const scenario = this.scenarioStates();
    return new Map((this.dashboard()?.widgets ?? []).map(({ id }) => {
      const inScenario = scenario?.get(id);
      if (inScenario) return [id, inScenario];
      const widget = loaded.get(id);
      return [id, !widget || this.loading() || this.retrying().has(id) ? LOADING
        : { data: widget.data ?? null, loading: false, failed: widget.failed }];
    }));
  });

  /**
   * WO-2026-12 W-7: while the roadmap's scenario is on, the roadmap widgets show its answer; null = off, everything as
   * without it. Until the first answer the live figures stand (no moves yet: the same); after a change of the page's
   * figures the roadmap widgets wait for the scenario worked out on the new view.
   */
  private readonly scenarioStates = computed<ReadonlyMap<string, WidgetState<unknown>> | null>(() => {
    if (!this.scenario.active()) return null;
    const stale = this.scenario.stale();
    const failed = this.scenario.error() !== null;
    const answer = this.scenario.answer();
    const states = new Map<string, WidgetState<unknown>>();
    for (const w of this.dashboard()?.widgets ?? []) {
      if (!w.widgetKey.startsWith('roadmap.')) continue;
      if (stale) {
        states.set(w.id, failed ? FAILED : LOADING);
        continue;
      }
      const answered = answer?.widgets.find(x => x.widgetId === w.id);
      if (answered) states.set(w.id, { data: answered.data ?? null, loading: false, failed: answered.failed });
    }
    return states;
  });

  /** The question before the scenario's moves are dropped (W-7). */
  private readonly scenarioConfirm = viewChild<ConfirmDialogComponent>('scenarioConfirm');
  readonly scenarioQuestion = signal<{ title: string; message: string; confirm: string; cancel: string }>(
    { title: '', message: '', confirm: '', cancel: '' });
  private scenarioAnswer: ((yes: boolean) => void) | null = null;

  /** The whole dashboard failed (also every widget on its own): one message instead of a page of them. */
  readonly failure = computed<{ reason: string } | null>(() => {
    const reason = this.failed();
    return reason !== null || [...this.states().values()].every(s => s.failed) ? { reason: reason ?? '' } : null;
  });

  /** Why a widget has no data (WidgetData.note), by id. */
  readonly notes = computed<ReadonlyMap<string, string | null | undefined>>(() =>
    new Map((this.data()?.widgets ?? []).map(w => [w.widgetId, w.note])));

  // ── Context (WO-2026-12 F-8) ──────────────────────────
  /** The context of the last answer, for a dashboard that uses it. */
  readonly context = computed(() => this.usesContext() ? this.data()?.context ?? null : null);
  /** A picker in place of the figures: the dashboard requires a department or project it was not given. */
  readonly pickerInPlace = computed(() => !this.loading() && !!this.context()?.missing);
  /** A workspace to choose above the figures: the office is not settled, nothing required is missing. */
  readonly pickerAbove = computed(() => !this.loading() && !this.context()?.missing && pickerKind(this.context()) === 'office');
  readonly refreshing = signal(false);
  /** When the figures on screen were loaded ("Data as of" in print for a dashboard without the context). */
  private readonly loadedAt = signal<Date | null>(null);
  readonly asOf = computed(() => this.context()?.computedAt ?? this.loadedAt()?.toISOString() ?? null);

  /** The print header's facts: what the figures are for. */
  readonly printFacts = computed(() => {
    const facts: { label: string; value: string }[] = [];
    const ws = this.workspaceId();
    const context = this.context();
    const office = context?.office;
    if (office?.isPinned) facts.push({ label: 'Workspace', value: office.title });
    else if (this.workspaces().length === 1) facts.push({ label: 'Workspace', value: this.workspaces()[0].title });
    else if (this.workspaces().length > 1 || ws) facts.push({ label: 'Workspace', value: this.workspaces().find(w => w.id === ws)?.title ?? 'All workspaces' });
    if (this.takesYear()) facts.push({ label: 'Year', value: String(this.year()) });
    if (context) {
      if (context.departmentName) facts.push({ label: 'Department', value: context.departmentName });
      else if (this.settings()?.filterBar.departments) facts.push({ label: 'Department', value: 'All departments' });
      if (context.projectName) facts.push({ label: 'Project', value: [context.projectCode, context.projectName].filter(Boolean).join(' · ') });
      if (context.projectType || this.settings()?.filterBar.projectType) facts.push({ label: 'Type', value: context.projectType ?? 'All types' });
      if (context.rag || this.settings()?.filterBar.rag) facts.push({ label: 'RAG', value: context.rag ?? 'All' });
      // A named period with its days; a range of days is its days already.
      const days = `${dayWords(context.periodFrom)} – ${dayWords(context.periodTo)}`;
      const label = periodLabel(context.period);
      facts.push({ label: 'Period', value: label === days ? days : `${label} (${days})` });
    }
    return facts;
  });

  // ── Arranging (WO-2026-15 DB-3) ───────────────────────
  /** The order being arranged (widget ids); null = not arranging. Another dashboard ends it, saving nothing. */
  private readonly arrangeOrder = linkedSignal<string | undefined, readonly string[] | null>({
    source: () => this.dashboard()?.id, computation: () => null,
  });
  readonly arranging     = computed(() => this.arrangeOrder() !== null);
  readonly layoutBusy    = signal(false);
  readonly layoutError   = signal<string | null>(null);
  /** The arrange bar's live region: "Moved … to position n of m." */
  readonly arrangeStatus = signal('');

  /** Something to arrange: the widgets are drawn and there are two or more. */
  readonly canArrange = computed(() =>
    this.page() === 'dashboard' && this.dashboard()!.widgets.length > 1 && !this.failure() && !this.pickerInPlace());

  /** The widgets as drawn: in the order being arranged while arranging. */
  readonly bodyWidgets = computed<readonly DashboardViewWidget[]>(() => {
    const widgets = this.dashboard()?.widgets ?? [];
    const order = this.arrangeOrder();
    if (!order) return widgets;
    const byId = new Map(widgets.map(w => [w.id, w]));
    return order.map(id => byId.get(id)).filter((w): w is DashboardViewWidget => !!w);
  });

  /** A tab was just chosen (the effect below returns the focus to it). */
  tabPicked = false;

  /** What the drill-down drawer is showing; null = closed. */
  readonly drill = linkedSignal<string | undefined, DrilldownRequest | null>({ source: () => this.dashboard()?.id, computation: () => null });

  constructor() {
    this.loadMine();
    this.navigator.attach({ dashboard: this.dashboard, tabs: this.tabs, values: this.values });
    this.scenario.attach({
      dashboardId: () => this.dashboard()?.id,
      options: () => this.options(),
      live: () => this.data(),
      ask: (reason, moves) => this.askScenario(reason, moves),
    });

    // W-7: another dashboard ends the scenario (with moves, the route's guard has asked).
    effect(() => {
      const id = this.dashboard()?.id;
      untracked(() => {
        const owner = this.scenario.owner();
        if (owner && owner.dashboardId !== id) this.scenario.stop();
      });
    });

    // The old addresses become the dashboard's own.
    effect(() => {
      const dashboard = this.dashboard();
      if (dashboard && this.address().has('systemKey')) {
        const params = addressParams(this.values());
        untracked(() => this.router.navigate(['/dashboard', dashboard.id], { queryParams: params, replaceUrl: true }));
      }
    });

    // A value the page does not use is left out of the address (with why, when it is not a value at all).
    effect(() => {
      const read = this.read();
      if (!read || this.address().has('systemKey')) return;
      const clean = addressParams(read.values);
      if (sameParams(clean, rawParams(this.query()))) return;
      untracked(() => {
        if (read.problems.length) this.addressNotes.set(read.problems);
        this.router.navigate([], { relativeTo: this.route, queryParams: clean, replaceUrl: true });
      });
    });

    effect(() => this.printer.setPaper(this.settings()?.paperSize ?? 'a4Landscape'));

    effect(() => {
      const wanted = this.wanted();
      untracked(() => { if (wanted) this.load(); });
    });

    // The header, and the tab bar in it, is drawn anew for another dashboard: keyboard focus stays on the tab.
    effect(() => {
      const id = this.dashboard()?.id;
      if (!id || !this.tabPicked) return;
      this.tabPicked = false;
      afterNextRender(() => {
        if (document.activeElement === document.body) {
          this.host.nativeElement.querySelector<HTMLElement>('.dt__tab--active')?.focus();
        }
      }, { injector: this.injector });
    });
  }

  // ── Loading ───────────────────────────────────────────
  loadMine(): void {
    this.listFailed.set(null);
    this.api.getMine().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: dashboards => this.mine.set(dashboards),
      error: err => { if (!this.mine()) this.listFailed.set(showErrorHere(err) ?? ''); },
    });
  }

  /** `keep`: the figures on screen stay until the new ones arrive (an action item was created, Refresh). */
  load(keep = false): void {
    const dashboard = this.dashboard();
    if (!dashboard) return;
    keep &&= !this.loading() && this.failed() === null;   // nothing on screen to keep
    this.request?.unsubscribe();
    this.scenario.reload();   // W-7: the moves are worked out again on the new view (nothing while it is off)
    this.retrying.set(new Set());
    this.refreshing.set(keep);
    if (!keep) {
      this.failed.set(null);
      this.loading.set(true);
    }
    this.request = this.api.getDashboardData(dashboard.id, this.options()).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: data => {
        this.data.set(data);
        this.failed.set(null);
        this.loading.set(false);
        this.refreshing.set(false);
        this.loadedAt.set(new Date());
        // The dashboard changed since the list was loaded: take its new layout.
        if (data.widgets.map(w => w.widgetId).join() !== dashboard.widgets.map(w => w.id).join()) this.loadMine();
        // A workspace in the address that the dashboard does not offer (unknown or hidden alike) is left out and
        // forgotten; the one in use (or all) is remembered for the session when there is a choice (DB-1) — chosen
        // here or come with a link.
        const ws = this.values().ws;
        const userId = this.user()?.userId;
        if (ws && !data.workspaces.some(w => w.id.toLowerCase() === ws)) {
          this.memory.forget(userId, dashboard.id);
          this.addressNotes.set([...this.addressNotes(), 'The workspace in the address is not one this dashboard offers you, so it was left out.']);
          this.write(withWorkspace(this.values(), null), false);
        } else if (data.workspaces.length > 1) {
          this.memory.set(userId, dashboard.id, ws ?? '');
        }
      },
      error: (err: HttpErrorResponse) => {
        this.refreshing.set(false);
        if (keep) return;   // the toast says it; the figures stay
        this.failed.set(showErrorHere(err) ?? '');
        this.loading.set(false);
        if (err.status === 404) this.loadMine();   // not assigned any more
      },
    });
  }

  // ── Writing the address (WO-2026-12 F-8) ──────────────
  /** The same dashboard for other values; `clearNotes` = a choice of the user's (the notes about the address go). */
  write(change: AddressChange, clearNotes = true): void {
    if (clearNotes) this.addressNotes.set([]);
    this.router.navigate([], { relativeTo: this.route, queryParams: addressParams(change.values), replaceUrl: !change.push });
  }

  /**
   * Remembered at once: an address without `ws` reads the memory, so "All workspaces" must replace the remembered one
   * before the address loses it. The answer then confirms (or forgets) it in `load`.
   */
  setWorkspace(id: string): void {
    const dashboard = this.dashboard();
    if (dashboard) this.memory.set(this.user()?.userId, dashboard.id, id);
    this.write(withWorkspace(this.values(), id || null));
  }
  setYear(year: number): void { this.write(withFilter(this.values(), 'year', year === this.thisYear ? null : String(year))); }
  setDepartment(key: string | null): void { this.write(withDepartment(this.values(), key)); }
  setProject(id: string | null): void { this.write(withProject(this.values(), id)); }
  setFilter(key: 'type' | 'rag' | 'period', value: string | null): void { this.write(withFilter(this.values(), key, value)); }

  print(): void {
    this.printer.print();
  }

  /** DB-1: an address without a workspace takes the one last chosen on this dashboard in this session ('' = all). */
  private remembered(query: ParamMap, dashboardId: string): ParamMap {
    if (namesWorkspace(query)) return query;
    const ws = this.memory.get(this.user()?.userId, dashboardId);
    return ws ? convertToParamMap({ ...rawParams(query), ws }) : query;
  }

  /** One widget's "Try again". */
  retry(widget: DashboardViewWidget): void {
    const dashboard = this.dashboard();
    if (!dashboard) return;
    if (this.scenario.active() && widget.widgetKey.startsWith('roadmap.')) {   // W-7: the scenario's answer failed
      this.scenario.retry();
      return;
    }
    const wanted = this.wanted();
    const done = () => this.retrying.update(ids => new Set([...ids].filter(id => id !== widget.id)));
    this.retrying.update(ids => new Set(ids).add(widget.id));
    this.api.getWidgetData({ dashboardId: dashboard.id, widgetId: widget.id }, this.options())
      .pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: loaded => {
          if (this.wanted() !== wanted) return;   // another dashboard, year or workspace by now
          this.data.update(d => d && { ...d, widgets: d.widgets.map(w => w.widgetId === widget.id ? loaded : w) });
          done();
        },
        error: err => { showErrorHere(err); done(); },
      });
  }

  // ── Arranging (WO-2026-15 DB-3) ───────────────────────
  startArranging(): void {
    const dashboard = this.dashboard();
    if (!dashboard) return;
    this.arrangeOrder.set(dashboard.widgets.map(w => w.id));
    this.layoutError.set(null);
    this.arrangeStatus.set('');
    this.focusLater('#dash-arrange-title');
  }

  /** A widget dropped elsewhere or moved by a button: drawn at once, said in the live region. */
  arranged(move: ArrangeMove): void {
    this.arrangeOrder.set(move.order);
    const widget = this.dashboard()?.widgets.find(w => w.id === move.movedId);
    if (widget) this.arrangeStatus.set(movedSentence(widget.customTitle || widget.title, move.order.indexOf(move.movedId) + 1, move.order.length));
  }

  cancelArranging(): void {
    this.arrangeOrder.set(null);
    this.layoutError.set(null);
    this.focusLater('#dash-arrange');
  }

  /** Done: one save when the order changed; the answer is the dashboard in the order the server keeps. */
  doneArranging(): void {
    const dashboard = this.dashboard();
    const order = this.arrangeOrder();
    if (!dashboard || !order) return;
    if (order.join() === dashboard.widgets.map(w => w.id).join()) {
      this.cancelArranging();
      return;
    }
    this.saveLayout(this.api.saveMyLayout(dashboard.id, order), 'Your order of this dashboard is saved.');
  }

  /** "Reset to the standard order": removes the user's own order. */
  resetLayout(): void {
    const dashboard = this.dashboard();
    if (dashboard) this.saveLayout(this.api.resetMyLayout(dashboard.id), 'This dashboard is back in its standard order.');
  }

  private saveLayout(request: ReturnType<DashboardWidgetService['saveMyLayout']>, done: string): void {
    this.layoutBusy.set(true);
    this.layoutError.set(null);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: saved => {
        this.layoutBusy.set(false);
        this.mine.update(list => list?.map(d => d.id === saved.id ? saved : d) ?? list);
        this.arrangeOrder.set(null);
        this.toast.success(done);
        this.focusLater('#dash-arrange');
      },
      error: err => {
        this.layoutBusy.set(false);
        this.layoutError.set(showErrorHere(err) ?? 'Your order could not be saved. Try again.');
        if (err?.status === 404) this.loadMine();   // not assigned any more
      },
    });
  }

  private focusLater(selector: string): void {
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus(), { injector: this.injector });
  }

  // ── Scenario (WO-2026-12 W-7) ─────────────────────────
  /**
   * Leaving the dashboard while the roadmap's scenario holds moves asks first (the route's `dashboardLeaveGuard`); another
   * view of the same dashboard — a filter, the workspace, a drill on it — keeps them.
   */
  canLeave(url: string): boolean | Promise<boolean> {
    if (!this.scenario.hasMoves() || this.isThisDashboard(url)) return true;
    return this.askScenario('leave', this.scenario.moveCount()).then(yes => {
      if (yes) this.scenario.stop();
      return yes;
    });
  }

  /** The browser's own warning on reload or close while the scenario holds moves. */
  warnBeforeUnload(event: BeforeUnloadEvent): void {
    if (!this.scenario.hasMoves()) return;
    event.preventDefault();
    event.returnValue = '';
  }

  /**
   * The shared confirm dialog; resolves with the answer. Closed without one (Escape — HK-2's dialog gives focus back
   * itself) or left open by the next question, it is a "no": the scenario stays and so does the page.
   */
  askScenario(reason: ScenarioAsk, moves: number): Promise<boolean> {
    const dialog = this.scenarioConfirm();
    if (!dialog) return Promise.resolve(true);
    this.scenarioAnswer?.(false);
    const count = plural(moves, 'move');
    const are = moves === 1 ? 'is' : 'are';
    this.scenarioQuestion.set(reason === 'end'
      ? {
        title: 'End the scenario?',
        message: `Your ${count} ${are} not saved anywhere. Ending the scenario drops ${moves === 1 ? 'it' : 'them'}; the live plans stay as they are.`,
        confirm: 'End scenario', cancel: 'Keep the scenario',
      }
      : {
        title: 'Leave the scenario?',
        message: `Your ${count} on the roadmap ${are} not saved anywhere. Leaving this dashboard drops ${moves === 1 ? 'it' : 'them'}; the live plans stay as they are.`,
        confirm: 'Leave', cancel: 'Stay',
      });
    const opener = document.activeElement as HTMLElement | null;
    return new Promise<boolean>(resolve => {
      const answer = (yes: boolean, dismissed = false) => {
        if (this.scenarioAnswer !== answer) return;
        this.scenarioAnswer = null;
        resolve(yes);
        if (!yes && !dismissed) afterNextRender(() => opener?.focus(), { injector: this.injector });
      };
      this.scenarioAnswer = answer;
      afterNextRender(() => {
        dialog.open();
        dialog.modalEl?.nativeElement.addEventListener('hidden.bs.modal', () => answer(false, true), { once: true });
      }, { injector: this.injector });
    });
  }

  scenarioAnswered(yes: boolean): void {
    this.scenarioAnswer?.(yes);
  }

  /** The address names the dashboard open here: `/dashboard` (the first tab), its id or its old address. */
  private isThisDashboard(url: string): boolean {
    const current = this.dashboard()?.id;
    const match = /^\/dashboard(?:\/([^/]+))?$/.exec(url.split(/[?#]/)[0].replace(/\/+$/, ''));
    if (!current || !match) return false;
    const segment = match[1];
    const target = !segment ? this.tabs()[0]?.id
      : GUID.test(segment) ? segment.toLowerCase()
      : this.mine()?.find(d => d.systemKey === segment)?.id;
    return target === current;
  }

  // ── Drill-down ────────────────────────────────────────
  /** A list is narrowed to the chosen workspace, like the figure it explains; a dashboard drill goes through the navigator. */
  openDrill(request: WidgetDrill): void {
    if (request.kind === 'dashboard') {
      this.navigator.open(request);
      return;
    }
    const workspaceId = this.workspaceId();
    this.drill.set(request.kind === 'actions' && workspaceId
      ? { ...request, filter: { workspaceId, ...request.filter } }
      : request);
  }
}
