import {
  ChangeDetectionStrategy, Component, ElementRef, HostListener, Injector, afterNextRender, computed, effect, inject, input,
  output, signal, untracked, viewChild,
} from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { RouterLink } from '@angular/router';

import { ActionItemService } from '../../../core/services/action-item.service';
import { DashboardWidgetService } from '../../../services/dashboard-widget.service';
import { ActionItemSubItemService } from '../../../services/action-item-sub-item.service';
import { ActionItem, ActionItemFilter, ActionStatus } from '../../../core/models/action-item.model';
import { ActionItemSubItem } from '../../../models/action-item-sub-item.model';
import { ActionItemStatusCount, DashboardContextValues, DrillKpiMeasures } from '../../../models/dashboard-widget.model';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { PriorityBadgeComponent } from '../../../shared/components/priority-badge/priority-badge.component';
import { actionDueNote, actionDueTone } from '../../../shared/utils/action-due.util';
import { ActionDrill, DrillNext, DrillRow, DrilldownRequest, needsWidget } from './drilldown.model';
import { kpiActualRow, kpiTargetRow, milestoneLevelRow, subItemRow } from '../widgets/drill-levels';

const PAGE_SIZE = 20;

/** One open level of the drawer with what it has loaded — kept while a deeper level is open, so Back is instant. */
class Level {
  readonly actions   = signal<ActionItem[]>([]);
  readonly total     = signal(0);
  readonly loading   = signal(false);
  /** Failures show the drawer's own line; the server's reason, if any, comes in the toast as before. */
  readonly failed    = signal(false);
  /** Grouped lists: each status's count, from the server (WO-2026-11 D-5). */
  readonly groups    = signal<ActionItemStatusCount[]>([]);
  /** Milestones / sub-items as rows, KPI targets and actuals. */
  readonly rows      = signal<DrillRow[]>([]);
  readonly kpi       = signal<DrillKpiMeasures | null>(null);
  /** The last page listed; `failedPage` is the one to ask again after a failure. */
  pageNumber = 0;
  failedPage: number | null = null;
  token      = 0;
  /** The row whose "next" button opened the level above this one — focus goes back to it. */
  opener: string | null = null;
  scrollTop  = 0;

  constructor(readonly request: DrilldownRequest) {}
}

/**
 * Right-hand drawer that lists what is behind a chart segment or stat card.
 * Every row links to that item's own page, so a dashboard number can always
 * be followed down to the records that make it up.
 * <p>
 * WO-2026-11 D-5: a row can open a deeper level inside the drawer (a project's milestones,
 * a milestone's items, an item's sub-items, a KPI's targets and actuals, a person's figures and
 * items). Each level lists exactly the number its row showed. A breadcrumb and Back lead up;
 * Esc goes back one level before it closes; focus moves to the level's heading and, on Back,
 * to the button that opened the level; on close it returns to where it was before.
 * </p>
 */
@Component({
  selector: 'app-drilldown-panel',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DatePipe, NgTemplateOutlet, StatusBadgeComponent, PriorityBadgeComponent],
  templateUrl: './drilldown-panel.component.html',
  styleUrl: './drilldown-panel.component.scss',
})
export class DrilldownPanelComponent {
  private readonly actionSvc  = inject(ActionItemService);
  private readonly widgetSvc  = inject(DashboardWidgetService);
  private readonly subItemSvc = inject(ActionItemSubItemService);
  private readonly injector   = inject(Injector);

  /** What to show; null closes the drawer. */
  readonly request     = input<DrilldownRequest | null>(null);
  /** The workspace the dashboard is narrowed to: deeper levels are narrowed the same way (WO-2026-11 D-5). */
  readonly workspaceId = input<string | undefined>(undefined);
  /** The year the strategy figures measure: a KPI's targets and actuals are of that year. */
  readonly year        = input<number | undefined>(undefined);
  /**
   * WO-2026-12 F-8: the dashboard's department, type, RAG and period — a widget's list goes through its route with
   * them, so a portfolio widget's list is narrowed as its figure is (every other widget's route ignores them).
   */
  readonly context     = input<DashboardContextValues>({});
  readonly closed      = output<void>();

  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');
  private readonly body    = viewChild<ElementRef<HTMLElement>>('body');

  readonly levels  = signal<Level[]>([]);
  readonly level   = computed(() => this.levels().at(-1) ?? null);
  readonly current = computed(() => this.level()?.request ?? null);

  /** What had focus before the drawer opened. */
  private returnFocus: HTMLElement | null = null;

  readonly ActionStatus = ActionStatus;

  constructor() {
    effect(() => {
      const req = this.request();
      untracked(() => {
        const wasOpen = this.levels().length > 0;
        for (const l of this.levels()) l.token++;   // late answers of the old levels are dropped
        if (!req) {
          this.levels.set([]);
          if (wasOpen) this.restoreFocus();
          return;
        }
        if (!wasOpen) this.returnFocus = document.activeElement instanceof HTMLElement ? document.activeElement : null;
        const first = new Level(req);
        this.levels.set([first]);
        this.load(first);
        this.focusHeading();
      });
    });
  }

  // ── Levels ──────────────────────────────────────────────────────────────

  /** A row's deeper level can be opened here: the levels that ask through the widget need one. */
  canOpen(next: DrillNext | undefined): next is DrillNext {
    if (!next) return false;
    return !needsWidget(next.request) || !!(next.request.widget ?? this.current()?.widget);
  }

  /** Opens a row's deeper level; `opener` names the button, so Back can return focus to it. */
  openNext(next: DrillNext, opener: string): void {
    const parent = this.level();
    if (!parent || !this.canOpen(next)) return;
    parent.opener = opener;
    parent.scrollTop = this.body()?.nativeElement.scrollTop ?? 0;
    const level = new Level({ ...next.request, widget: next.request.widget ?? parent.request.widget });
    this.levels.update(list => [...list, level]);
    this.load(level);
    this.focusHeading();
  }

  /** Back to level `index` (0 = the first); its rows are as they were. */
  goTo(index: number): void {
    const list = this.levels();
    if (index < 0 || index >= list.length - 1) return;
    for (const l of list.slice(index + 1)) l.token++;
    const target = list[index];
    this.levels.set(list.slice(0, index + 1));
    afterNextRender(() => {
      const body = this.body()?.nativeElement;
      if (body) body.scrollTop = target.scrollTop;
      const opener = target.opener
        ? body?.querySelector<HTMLElement>(`[data-next="${CSS.escape(target.opener)}"]`)
        : null;
      (opener ?? this.heading()?.nativeElement)?.focus();
    }, { injector: this.injector });
  }

  back(): void {
    this.goTo(this.levels().length - 2);
  }

  // ── Loading ─────────────────────────────────────────────────────────────

  private load(level: Level): void {
    const req = level.request;
    switch (req.kind) {
      case 'actions':
        this.loadPage(level, 1);
        if (req.groupByStatus && req.widget) this.loadGroups(level);
        break;
      case 'rows':
        level.rows.set(req.rows);
        level.total.set(req.rows.length);
        break;
      case 'milestones':
        this.loadMilestones(level);
        break;
      case 'kpi':
        this.loadKpi(level);
        break;
      case 'subitems':
        this.loadSubItems(level);
        break;
    }
  }

  /** The filter a level lists with: the dashboard's chosen workspace narrows deeper levels as it does the first. */
  private filterOf(level: Level, pageNumber: number): ActionItemFilter {
    const req = level.request;
    if (req.kind !== 'actions') throw new Error('not an action list');
    const workspaceId = this.workspaceId();
    return {
      ...(workspaceId ? { workspaceId } : {}),
      ...req.filter,
      pageNumber,
      pageSize: PAGE_SIZE,
      sortBy: req.groupByStatus && req.widget ? 'statusDue' : 'dueDate',
      sortDescending: false,
    };
  }

  private loadPage(level: Level, page: number): void {
    const req = level.request;
    if (req.kind !== 'actions') return;

    const token  = ++level.token;
    const filter = this.filterOf(level, page);
    level.loading.set(true);
    level.failed.set(false);
    // A stored dashboard's widget lists through its scoped route (WO-2026-11 D-2).
    const call = req.widget ? this.widgetSvc.getItems(req.widget, filter, req.scope === 'mine', req.measure, this.contextOf(req))
      : req.scope === 'mine' ? this.actionSvc.getMyActions(filter) : this.actionSvc.getAll(filter);

    call.subscribe({
      next: r => {
        if (token !== level.token) return;
        const result = r.data;
        level.actions.update(list => page === 1 ? result.items : [...list, ...result.items]);
        level.total.set(result.totalCount);
        level.pageNumber = page;
        level.failedPage = null;
        level.loading.set(false);
      },
      error: () => {
        if (token !== level.token) return;
        level.failedPage = page;
        level.loading.set(false);
        level.failed.set(true);
      },
    });
  }

  private loadGroups(level: Level): void {
    const req = level.request;
    if (req.kind !== 'actions' || !req.widget) return;
    const token = level.token;
    this.widgetSvc.getStatusCounts(req.widget, this.filterOf(level, 1), req.scope === 'mine', req.measure, this.contextOf(req)).subscribe({
      next: groups => { if (token === level.token) level.groups.set(groups); },
      error: () => {
        if (token !== level.token) return;
        level.failedPage ??= 1;
        level.failed.set(true);
      },
    });
  }

  /** The page's context with the list's own values over it (WO-2026-12 W-1: a department row's figure). */
  private contextOf(req: ActionDrill): DashboardContextValues {
    return req.context ? { ...this.context(), ...req.context } : this.context();
  }

  private loadMilestones(level: Level): void {
    const req = level.request;
    if (req.kind !== 'milestones' || !req.widget) return;
    const token = ++level.token;
    level.loading.set(true);
    level.failed.set(false);
    this.widgetSvc.getProjectMilestones(req.widget, req.projectId, this.workspaceId()).subscribe({
      next: data => {
        if (token !== level.token) return;
        const rows = data.milestones.map(m => milestoneLevelRow(m, data.projectName));
        level.rows.set(rows);
        level.total.set(rows.length);
        level.loading.set(false);
      },
      error: () => this.failLevel(level, token),
    });
  }

  private loadKpi(level: Level): void {
    const req = level.request;
    if (req.kind !== 'kpi' || !req.widget) return;
    const token = ++level.token;
    level.loading.set(true);
    level.failed.set(false);
    this.widgetSvc.getKpiMeasures(req.widget, req.kpiId, this.year(), this.workspaceId()).subscribe({
      next: data => {
        if (token !== level.token) return;
        level.kpi.set(data);
        level.total.set((data.targets?.length ?? 0) + (data.actuals?.length ?? 0));
        level.loading.set(false);
      },
      error: () => this.failLevel(level, token),
    });
  }

  private loadSubItems(level: Level): void {
    const req = level.request;
    if (req.kind !== 'subitems') return;
    const token = ++level.token;
    level.loading.set(true);
    level.failed.set(false);
    this.subItemSvc.list(req.actionItemId).subscribe({
      next: r => {
        if (token !== level.token) return;
        const rows = (r.data?.items ?? []).map((s: ActionItemSubItem) => subItemRow(s));
        level.rows.set(rows);
        level.total.set(rows.length);
        level.loading.set(false);
      },
      error: () => this.failLevel(level, token),
    });
  }

  private failLevel(level: Level, token: number): void {
    if (token !== level.token) return;
    level.loading.set(false);
    level.failed.set(true);
  }

  hasMore(level: Level): boolean {
    return level.actions().length < level.total();
  }

  loadMore(level: Level): void {
    this.loadPage(level, level.pageNumber + 1);
  }

  /** Asks again for what failed: the page that failed (and the group counts of a grouped list). */
  retry(level: Level): void {
    if (level.request.kind === 'actions') {
      const page = level.failedPage ?? Math.max(1, level.pageNumber);
      this.loadPage(level, page);
      if (page === 1 && level.request.groupByStatus && level.request.widget) this.loadGroups(level);
    } else {
      this.load(level);
    }
  }

  // ── Rows ────────────────────────────────────────────────────────────────

  /** The header before `item` in a grouped list: its status's label and count, when it starts a group. */
  groupBefore(level: Level, index: number): ActionItemStatusCount | null {
    const req = level.request;
    if (req.kind !== 'actions' || !req.groupByStatus) return null;
    const items = level.actions();
    const status = items[index].status;
    if (index > 0 && items[index - 1].status === status) return null;
    return level.groups().find(g => g.status === status) ?? null;
  }

  /** An item with sub-items leads to them (WO-2026-11 D-5). */
  subItemsNext(item: ActionItem): DrillNext | undefined {
    if (!item.subItemCount) return undefined;
    return {
      label: `${item.subItemCount} sub-item${item.subItemCount === 1 ? '' : 's'}`,
      request: { kind: 'subitems', actionItemId: item.id, title: item.title, subtitle: `Sub-items of ${item.actionId}` },
    };
  }

  readonly targetRow = kpiTargetRow;
  readonly actualRow = kpiActualRow;

  assignees(item: ActionItem): string {
    const list = item.assignees ?? [];
    if (list.length === 0) return 'Unassigned';
    return list.length === 1 ? list[0].fullName : `${list[0].fullName} +${list.length - 1}`;
  }

  /** Only an open item gets a note (shared/utils/action-due.util.ts). */
  dueNote(item: ActionItem): string {
    return actionDueNote(item, days => days === 0 ? 'Due today' : days === 1 ? 'Due tomorrow' : `in ${days}d`);
  }

  isLate(item: ActionItem): boolean {
    return actionDueTone(item) === 'late';
  }

  // ── Focus, Back, close ─────────────────────────────────────────────────

  private focusHeading(): void {
    afterNextRender(() => this.heading()?.nativeElement.focus(), { injector: this.injector });
  }

  private restoreFocus(): void {
    const target = this.returnFocus;
    this.returnFocus = null;
    if (target?.isConnected) afterNextRender(() => target.focus(), { injector: this.injector });
  }

  close(): void {
    this.closed.emit();
  }

  /** Esc goes back one level; on the first it closes the drawer. */
  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (!this.request()) return;
    if (this.levels().length > 1) this.back();
    else this.close();
  }
}
