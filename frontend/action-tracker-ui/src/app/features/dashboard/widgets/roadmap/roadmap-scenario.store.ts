import { Injectable, OnDestroy, computed, inject, signal } from '@angular/core';
import { Subscription } from 'rxjs';

import { showErrorHere } from '../../../../core/http/server-reason';
import { DashboardData, DashboardDataOptions, WidgetData, WidgetRef } from '../../../../models/dashboard-widget.model';
import { RoadmapGanttData, RoadmapScenarioAnswer, RoadmapScenarioMove } from '../../../../models/roadmap-widget.model';
import { DashboardWidgetService } from '../../../../services/dashboard-widget.service';
import { toWorkspaceCalendarRules } from '../../../../services/workspace-calendar.service';
import { CalendarRules } from '../../../../shared/utils/work-calendar.util';
import { toDay } from '../../../projects/components/project-gantt/gantt-layout.util';

/** A record a scenario moves: `p:<project id>` (its planned end) or `m:<milestone id>` (its planned due day). */
export type ScenarioKey = `p:${string}` | `m:${string}`;

export const projectKey   = (id: string): ScenarioKey => `p:${id.toLowerCase()}`;
export const milestoneKey = (id: string): ScenarioKey => `m:${id.toLowerCase()}`;

/** What the dashboard page tells the store ({@link RoadmapScenarioStore.attach}). */
export interface ScenarioPage {
  /** The dashboard open on the page. */
  dashboardId(): string | undefined;
  /** The page's workspace and context, as its figures are loaded with. */
  options(): DashboardDataOptions;
  /** The page's live answer: the plans as they are. */
  live(): DashboardData | null;
  /** Asks before the moves are dropped (turning the mode off, leaving the dashboard); true = drop them. */
  ask(reason: ScenarioAsk, moves: number): Promise<boolean>;
}

export type ScenarioAsk = 'end' | 'leave';

/** How long the keyboard's moves wait for the next key before the server is asked: one request per finished move. */
export const KEY_PAUSE_MS = 600;

/**
 * WO-2026-12 W-7 — the roadmap's scenario mode on one dashboard page (provided by DashboardViewComponent, so the builder's
 * preview has none and offers no switch). It holds the moves — a project's planned end, a gate's or key milestone's due
 * day — and the server's answer for them (`POST …/widgets/{gantt}/scenario`): every roadmap widget of the dashboard worked
 * out as if the moves were made. **Nothing is saved**: the moves live in this object only — never in the address, storage,
 * the user's layout or a request that writes — and go with the page; no live plan changes.
 *
 * One request per finished move: a drop asks at once, a key press after {@link KEY_PAUSE_MS} without another; while
 * dragging, only the widget redraws. A change of the page's figures (a filter, the workspace, Refresh) keeps the moves and
 * works them out on the new view; another dashboard ends the scenario (the page asks first when there are moves).
 */
@Injectable()
export class RoadmapScenarioStore implements OnDestroy {
  private readonly api = inject(DashboardWidgetService);

  private readonly page = signal<ScenarioPage | null>(null);

  /** The `roadmap.gantt` widget the scenario runs on; null = the mode is off. */
  readonly owner  = signal<WidgetRef | null>(null);
  readonly active = computed(() => this.owner() !== null);

  private readonly moveMap = signal<ReadonlyMap<ScenarioKey, RoadmapScenarioMove>>(new Map());
  readonly moveCount = computed(() => this.moveMap().size);
  readonly hasMoves  = computed(() => this.moveMap().size > 0);

  /** The server's last answer. */
  readonly answer = signal<RoadmapScenarioAnswer | null>(null);
  /** The answer is for another view of the page (a filter, the workspace or Refresh changed): the widgets wait for the new one. */
  readonly stale = signal(false);
  /** A request is on its way. */
  readonly pending = signal(false);
  /** The last request failed: the server's reason, or '' without one; null = it did not. */
  readonly error = signal<string | null>(null);

  private request: Subscription | null = null;
  private timer: ReturnType<typeof setTimeout> | null = null;

  /** The owner gantt's live data on the page: the plans as they are. */
  private readonly liveGantt = computed<RoadmapGanttData | null>(() => {
    const owner = this.owner();
    const live = this.page()?.live();
    const widget = owner ? live?.widgets.find(w => w.widgetId === owner.widgetId) : undefined;
    return (widget?.data as RoadmapGanttData | undefined) ?? null;
  });

  /** The planned day of every record the live roadmap draws (a project's end, a mark's due day). */
  private readonly plannedDays = computed<ReadonlyMap<ScenarioKey, string>>(() => {
    const days = new Map<ScenarioKey, string>();
    for (const group of this.liveGantt()?.groups ?? []) {
      for (const row of group.rows) {
        const end = toDay(row.plannedEndDate);
        if (end) days.set(projectKey(row.project.id), end);
        for (const m of row.milestones) {
          const due = toDay(m.plannedDueDate);
          if (due) days.set(milestoneKey(m.id), due);
        }
      }
    }
    return days;
  });

  /** The live order of the roadmap's rows (project id → place): a scenario redraws its rows where the plan has them. */
  readonly liveOrder = computed<ReadonlyMap<string, number>>(() => {
    const order = new Map<string, number>();
    for (const group of this.liveGantt()?.groups ?? []) {
      for (const row of group.rows) order.set(row.project.id.toLowerCase(), order.size);
    }
    return order;
  });

  /** Each project's working days (its workspace's calendar over the months drawn), from the answer. */
  readonly calendars = computed<ReadonlyMap<string, CalendarRules>>(() => {
    const owner = this.owner();
    const gantt = owner ? this.answerOf(owner.widgetId)?.data as RoadmapGanttData | undefined : undefined;
    const rules = new Map<string, CalendarRules>();
    for (const c of gantt?.scenario?.calendars ?? []) {
      const r = toWorkspaceCalendarRules(c.calendar).rules;
      for (const id of c.projectIds) rules.set(id.toLowerCase(), r);
    }
    return rules;
  });

  /** Called once by the page. */
  attach(page: ScenarioPage): void {
    this.page.set(page);
  }

  /** The answer's data of one widget. */
  answerOf(widgetId: string): WidgetData | undefined {
    return this.answer()?.widgets.find(w => w.widgetId === widgetId);
  }

  /** The day the scenario has moved a record to; null = where the plan has it. */
  dateOf(key: ScenarioKey): string | null {
    return this.moveMap().get(key)?.newDate ?? null;
  }

  /** The day the live plan has a record on; null when the live roadmap does not draw it. */
  plannedDay(key: ScenarioKey): string | null {
    return this.plannedDays().get(key) ?? null;
  }

  /** Switches the mode on for a gantt widget: one request without moves brings the calendars the drags use. */
  start(ref: WidgetRef): void {
    this.cancel();
    this.owner.set(ref);
    this.moveMap.set(new Map());
    this.answer.set(null);
    this.stale.set(false);
    this.error.set(null);
    this.send();
  }

  /** Switches the mode off; with moves, the page asks first. Resolves true when it is off. */
  async end(): Promise<boolean> {
    const page = this.page();
    if (this.hasMoves() && page && !(await page.ask('end', this.moveCount()))) return false;
    this.stop();
    return true;
  }

  /** Off at once: the moves and the answer go. */
  stop(): void {
    this.cancel();
    this.owner.set(null);
    this.moveMap.set(new Map());
    this.answer.set(null);
    this.stale.set(false);
    this.pending.set(false);
    this.error.set(null);
  }

  /**
   * One record moved to `day`; null or its planned day = back to the plan. A drop asks the server at once; `soon` (a key
   * press) waits for the next key.
   */
  move(key: ScenarioKey, day: string | null, soon = false): void {
    if (!this.active()) return;
    const before = this.moveMap();
    const next = new Map(before);
    if (!day || day === this.plannedDay(key)) next.delete(key);
    else next.set(key, key.startsWith('p:') ? { projectId: key.slice(2), newDate: day } : { milestoneId: key.slice(2), newDate: day });
    if (before.get(key)?.newDate === next.get(key)?.newDate) return;
    this.moveMap.set(next);
    if (soon) this.schedule();
    else this.send();
  }

  /** Every record back to the plan. */
  resetAll(): void {
    if (!this.hasMoves()) return;
    this.moveMap.set(new Map());
    this.send();
  }

  /** The page loaded its figures again (a filter, the workspace, Refresh): the moves are worked out on the new view. */
  reload(): void {
    if (!this.active()) return;
    this.stale.set(true);
    this.send();
  }

  /** "Try again" after a failure. */
  retry(): void {
    if (this.active()) this.send();
  }

  ngOnDestroy(): void {
    this.cancel();
  }

  private schedule(): void {
    this.clearTimer();
    this.timer = setTimeout(() => {
      this.timer = null;
      this.send();
    }, KEY_PAUSE_MS);
  }

  private send(): void {
    this.cancel();
    const owner = this.owner();
    const page = this.page();
    if (!owner || !page) return;
    if (page.dashboardId() !== owner.dashboardId) {   // another dashboard: the scenario has ended
      this.stop();
      return;
    }
    const sent = this.moveMap();
    this.pending.set(true);
    this.error.set(null);
    this.request = this.api.runScenario(owner, [...sent.values()], page.options()).subscribe({
      next: answer => {
        this.request = null;
        this.answer.set(answer);
        this.stale.set(false);
        this.pending.set(false);
        if (this.moveMap() === sent) this.settle(answer, owner.widgetId);
      },
      error: err => {
        this.request = null;
        this.pending.set(false);
        this.error.set(showErrorHere(err) ?? '');
      },
    });
  }

  /**
   * The days the server placed the moves on. The client placed them with the same rule on the same calendar, so they only
   * differ where the calendar was not known here; a move the server did not apply (its record not in this view) is kept.
   */
  private settle(answer: RoadmapScenarioAnswer, widgetId: string): void {
    const gantt = answer.widgets.find(w => w.widgetId === widgetId)?.data as RoadmapGanttData | undefined;
    const next = new Map(this.moveMap());
    let changed = false;
    for (const a of gantt?.scenario?.applied ?? []) {
      const key = a.projectId ? projectKey(a.projectId) : a.milestoneId ? milestoneKey(a.milestoneId) : null;
      const day = toDay(a.newDate);
      const move = key ? next.get(key) : undefined;
      if (key && move && day && move.newDate !== day) {
        next.set(key, { ...move, newDate: day });
        changed = true;
      }
    }
    if (changed) this.moveMap.set(next);
  }

  private cancel(): void {
    this.clearTimer();
    this.request?.unsubscribe();
    this.request = null;
  }

  private clearTimer(): void {
    if (this.timer !== null) clearTimeout(this.timer);
    this.timer = null;
  }
}
