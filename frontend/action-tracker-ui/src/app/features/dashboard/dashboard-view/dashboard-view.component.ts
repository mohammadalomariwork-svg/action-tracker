import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, effect, inject, linkedSignal, signal, untracked,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';

import { showErrorHere } from '../../../core/http/server-reason';
import { AuthUser } from '../../../core/models/auth.models';
import { AuthService } from '../../../core/services/auth.service';
import {
  DashboardData, DashboardDataOptions, DashboardView, DashboardViewWidget, WidgetState,
} from '../../../models/dashboard-widget.model';
import { DashboardWidgetService } from '../../../services/dashboard-widget.service';
import { BreadcrumbComponent, BreadcrumbItem } from '../../../shared/components/breadcrumb/breadcrumb.component';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
import { NewActionButtonComponent } from '../new-action/new-action-button.component';
import { NewActionDrawerComponent } from '../new-action/new-action-drawer.component';
import { NewActionLauncher } from '../new-action/new-action-launcher';
import { DashTabsComponent } from '../shared/dash-tabs.component';
import { dashboardIcon } from '../shared/dashboard-icon';
import { dashboardRows } from '../shared/dashboard-rows.util';
import { DrilldownPanelComponent } from '../shared/drilldown-panel.component';
import { DrilldownRequest } from '../shared/drilldown.model';
import { EMPTY_GROUPS, EmptyGroupMessage, emptyGroups } from '../widgets/widget-empty';
import { WidgetHostComponent } from './widget-host.component';

/** What is laid out: a widget, or the one message its whole group gives way to. */
interface Block {
  id: string;
  colSpan: number;
  widget?: DashboardViewWidget;
  message?: EmptyGroupMessage;
}

const LOADING: WidgetState<unknown> = { data: null, loading: true, failed: false };

const ROW_CLASS = {
  full: 'dash-full', halves: 'dash-grid dash-grid--2', thirds: 'dash-grid dash-grid--3',
  'one-two': 'dash-grid dash-grid--1-2', 'two-one': 'dash-grid dash-grid--2-1',
} as const;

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
 * the data of every widget in one — and one when the tab, the year or the workspace
 * changes. What is shown and what can be read is the server's decision: a widget missing
 * from the response is not drawn, and a chosen workspace can only narrow the figures.
 */
@Component({
  selector: 'app-dashboard-view',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe, FormsModule, NgTemplateOutlet, RouterLink, BreadcrumbComponent, PageHeaderComponent, DashTabsComponent, DrilldownPanelComponent,
    NewActionButtonComponent, NewActionDrawerComponent, WidgetHostComponent,
  ],
  providers: [NewActionLauncher],
  templateUrl: './dashboard-view.component.html',
  styleUrl: './dashboard-view.component.scss',
})
export class DashboardViewComponent {
  private readonly api        = inject(DashboardWidgetService);
  private readonly router     = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector   = inject(Injector);
  private readonly host       = inject<ElementRef<HTMLElement>>(ElementRef);

  // ── Which dashboard ───────────────────────────────────
  private readonly address = toSignal(inject(ActivatedRoute).paramMap, { requireSync: true });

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
    return dashboard && !this.isOverview()
      ? [{ label: 'Dashboard', route: '/dashboard' }, { label: dashboard.name }]
      : [{ label: 'Dashboard' }];
  });

  // ── Greeting (the standard Overview's header) ─────────
  private readonly user = toSignal(inject(AuthService).currentUser$, { initialValue: null as AuthUser | null });
  readonly greeting  = greeting();
  readonly today     = new Date();
  readonly firstName = computed(() => this.user()?.displayName?.split(' ')[0] || 'there');

  // ── Controls ──────────────────────────────────────────
  private readonly thisYear = this.today.getFullYear();
  readonly years     = [this.thisYear - 2, this.thisYear - 1, this.thisYear, this.thisYear + 1];
  readonly year      = signal(this.thisYear);
  readonly takesYear = computed(() => !!this.dashboard()?.widgets.some(w => w.takesYear));
  /** '' = all the workspaces the dashboard covers for the user. Starts over on another dashboard. */
  readonly workspaceId = linkedSignal({ source: () => this.dashboard()?.id, computation: () => '' });
  readonly workspaces  = computed(() => this.data()?.workspaces ?? []);

  private readonly options = computed<DashboardDataOptions>(() => ({
    year: this.takesYear() ? this.year() : undefined,
    workspaceId: this.workspaceId() || undefined,
  }));

  // ── Data ──────────────────────────────────────────────
  private readonly data = linkedSignal<string | undefined, DashboardData | null>({ source: () => this.dashboard()?.id, computation: () => null });
  private readonly loading = signal(true);
  /** Set when the whole dashboard failed to load: the server's reason, or '' without one. */
  private readonly failed  = signal<string | null>(null);
  private readonly retrying = signal<ReadonlySet<string>>(new Set());
  private request: Subscription | null = null;

  /** What the data is loaded for; a change loads it again. */
  private readonly wanted = computed(() => {
    const dashboard = this.dashboard();
    return dashboard?.widgets.length
      ? JSON.stringify([dashboard.id, this.options(), dashboard.widgets.map(w => w.id)])
      : null;
  });

  private readonly states = computed<ReadonlyMap<string, WidgetState<unknown>>>(() => {
    const loaded = new Map((this.data()?.widgets ?? []).map(w => [w.widgetId, w]));
    return new Map((this.dashboard()?.widgets ?? []).map(({ id }) => {
      const widget = loaded.get(id);
      return [id, !widget || this.loading() || this.retrying().has(id) ? LOADING
        : { data: widget.data ?? null, loading: false, failed: widget.failed }];
    }));
  });

  /** The whole dashboard failed (also every widget on its own): one message instead of a page of them. */
  readonly failure = computed<{ reason: string } | null>(() => {
    const reason = this.failed();
    return reason !== null || [...this.states().values()].every(s => s.failed) ? { reason: reason ?? '' } : null;
  });

  readonly rows = computed(() => {
    const widgets  = this.dashboard()?.widgets ?? [];
    const replaced = emptyGroups(widgets, id => this.states().get(id)?.data);
    const said     = new Set<string>();
    const blocks: Block[] = [];
    for (const widget of widgets) {
      const group = replaced.get(widget.id);
      if (!group) blocks.push({ id: widget.id, colSpan: widget.colSpan, widget });
      else if (!said.has(group)) {
        said.add(group);
        blocks.push({ id: group, colSpan: 3, message: EMPTY_GROUPS[group] });
      }
    }
    return dashboardRows(blocks).map(row => ({ id: row.items.map(b => b.id).join(), cssClass: ROW_CLASS[row.layout], blocks: row.items }));
  });

  /** A tab was just chosen (the effect below returns the focus to it). */
  tabPicked = false;

  /** What the drill-down drawer is showing; null = closed. */
  readonly drill = linkedSignal<string | undefined, DrilldownRequest | null>({ source: () => this.dashboard()?.id, computation: () => null });

  constructor() {
    this.loadMine();

    // The old addresses become the dashboard's own.
    effect(() => {
      const dashboard = this.dashboard();
      if (dashboard && this.address().has('systemKey')) {
        this.router.navigate(['/dashboard', dashboard.id], { replaceUrl: true });
      }
    });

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

  /** `keep`: the figures on screen stay until the new ones arrive (an action item was created). */
  load(keep = false): void {
    const dashboard = this.dashboard();
    if (!dashboard) return;
    keep &&= !this.loading() && this.failed() === null;   // nothing on screen to keep
    this.request?.unsubscribe();
    this.retrying.set(new Set());
    if (!keep) {
      this.failed.set(null);
      this.loading.set(true);
    }
    this.request = this.api.getDashboardData(dashboard.id, this.options()).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: data => {
        this.data.set(data);
        this.failed.set(null);
        this.loading.set(false);
        // The dashboard changed since the list was loaded: take its new layout.
        if (data.widgets.map(w => w.widgetId).join() !== dashboard.widgets.map(w => w.id).join()) this.loadMine();
      },
      error: (err: HttpErrorResponse) => {
        if (keep) return;   // the toast says it; the figures stay
        this.failed.set(showErrorHere(err) ?? '');
        this.loading.set(false);
        if (err.status === 404) this.loadMine();   // not assigned any more
      },
    });
  }

  /** One widget's "Try again". */
  retry(widget: DashboardViewWidget): void {
    const dashboard = this.dashboard();
    if (!dashboard) return;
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

  stateOf(widget: DashboardViewWidget): WidgetState<unknown> {
    return this.states().get(widget.id) ?? LOADING;
  }

  noteOf(widget: DashboardViewWidget): string | null {
    return this.data()?.widgets.find(w => w.widgetId === widget.id)?.note ?? null;
  }

  // ── Drill-down ────────────────────────────────────────
  /** A list is narrowed to the chosen workspace, like the figure it explains. */
  openDrill(request: DrilldownRequest): void {
    const workspaceId = this.workspaceId();
    this.drill.set(request.kind === 'actions' && workspaceId
      ? { ...request, filter: { workspaceId, ...request.filter } }
      : request);
  }
}
