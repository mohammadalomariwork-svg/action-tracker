import {
  ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, input, signal,
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { forkJoin, map } from 'rxjs';

import { MilestoneService } from '../../services/milestone.service';
import { ActionItemService } from '../../../../core/services/action-item.service';
import { ProjectResponse } from '../../models/project.models';
import { MilestoneResponse } from '../../models/milestone.models';
import { ActionItem, ActionStatus } from '../../../../core/models/action-item.model';
import { varianceLabel } from '../../../../shared/utils/actual-dates.util';
import { barGeometry, barStyle, ganttRange, monthTicks, todayPosition } from './gantt-layout.util';
import { GANTT_PAGE_SIZE, loadAllPages } from './gantt-data';
import { GanttRange, GanttTooltip, GanttTooltipExtra } from './gantt.model';

/**
 * The project's Gantt chart (WO-2026-11 P-3). Step 1 moved it out of
 * ProjectDetailComponent without changing what it shows or does: a month header,
 * a today line, the project bar, each milestone followed by its action items,
 * the project's items without a milestone, a hover tooltip and a legend.
 * The only change: every action item of the project is loaded, page by page
 * (the old single request stopped at the server's page limit of 100 without
 * saying so); if the server counts more than arrived, a notice says so.
 */
@Component({
  selector: 'app-project-gantt',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, RouterLink],
  templateUrl: './project-gantt.component.html',
  styleUrl: './project-gantt.component.scss',
})
export class ProjectGanttComponent implements OnInit {
  private readonly milestoneService = inject(MilestoneService);
  private readonly actionService = inject(ActionItemService);
  private readonly destroyRef = inject(DestroyRef);

  readonly project = input.required<ProjectResponse>();
  /** The project's completion rate (project stats), shown in the project bar's tooltip. */
  readonly completionRate = input<number | null | undefined>(null);

  readonly loading = signal(false);
  readonly milestones = signal<MilestoneResponse[]>([]);
  readonly actions = signal<ActionItem[]>([]);
  /** How many action items the server counted for the project (to name a shortfall). */
  readonly actionTotal = signal(0);
  readonly loadFailed = signal(false);
  readonly tooltip = signal<GanttTooltip | null>(null);

  readonly range = computed<GanttRange>(() => {
    const prj = this.project();
    return ganttRange(prj.plannedStartDate, prj.plannedEndDate, [
      ...this.milestones().map(ms => ({ start: ms.plannedStartDate, end: ms.plannedDueDate })),
      ...this.actions().map(a => ({ start: a.startDate, end: a.dueDate })),
    ]);
  });

  readonly months = computed(() => monthTicks(this.range()));

  /** Items per milestone, in due-date order. */
  private readonly actionsByMilestone = computed(() => {
    const groups = new Map<string, ActionItem[]>();
    for (const a of this.actions()) {
      if (!a.milestoneId) continue;
      const list = groups.get(a.milestoneId) ?? [];
      list.push(a);
      groups.set(a.milestoneId, list);
    }
    return groups;
  });

  /** The project's items that have no milestone (shown under "Standalone Actions", as before). */
  readonly itemsWithoutMilestone = computed(() => this.actions().filter(a => !a.milestoneId));

  /** Fewer items arrived than the server counted: shown, never hidden. */
  readonly missingActionCount = computed(() => Math.max(0, this.actionTotal() - this.actions().length));

  readonly varianceLabel = varianceLabel;

  ngOnInit(): void {
    this.load();
  }

  private load(): void {
    const projectId = this.project().id;
    this.loading.set(true);
    this.loadFailed.set(false);
    forkJoin({
      milestones: this.milestoneService.getByProject(projectId),
      actions: loadAllPages<ActionItem>(page => this.actionService.getAll({
        projectId,
        pageNumber: page,
        pageSize: GANTT_PAGE_SIZE,
        // Pages by creation time (the due-date sort has no tie-breaker, so equal due
        // dates could repeat or skip items between pages); shown in due-date order.
        sortBy: 'createdAt',
        sortDescending: false,
      }).pipe(map(res => res.data))),
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ milestones, actions }) => {
          this.now.set(Date.now());
          this.milestones.set([...(milestones.data ?? [])].sort((a, b) => a.sequenceOrder - b.sequenceOrder));
          this.actions.set(byDueDate(actions.items));
          this.actionTotal.set(actions.totalCount);
          this.loading.set(false);
        },
        error: () => {
          this.loadFailed.set(true);
          this.loading.set(false);
        },
      });
  }

  /**
   * The moment the today line marks: taken when the chart loads. (The project page read
   * the clock on every change-detection pass, so development builds threw
   * ExpressionChangedAfterItHasBeenChecked; the line moved by a hair per pass.)
   */
  private readonly now = signal(Date.now());

  readonly todayLeftPosition = computed(() => todayPosition(this.range(), this.now()));

  get todayLeft(): number {
    return this.todayLeftPosition();
  }

  barStyle(start: string | null | undefined, end: string | null | undefined): Record<string, string> {
    return barStyle(barGeometry(this.range(), start, end));
  }

  actionsForMilestone(milestoneId: string): ActionItem[] {
    return this.actionsByMilestone().get(milestoneId) ?? [];
  }

  actionBarClass(item: ActionItem): string {
    const STATUS_MAP: Record<string, ActionStatus> = {
      todo: ActionStatus.ToDo, inprogress: ActionStatus.InProgress,
      inreview: ActionStatus.InReview, done: ActionStatus.Done,
      overdue: ActionStatus.Overdue,
    };
    const st = typeof item.status === 'number'
      ? item.status
      : STATUS_MAP[String(item.status).toLowerCase()] ?? ActionStatus.ToDo;
    switch (st) {
      case ActionStatus.Done:       return 'gantt-bar--done';
      case ActionStatus.Overdue:    return 'gantt-bar--overdue';
      case ActionStatus.InProgress: return 'gantt-bar--inprogress';
      case ActionStatus.InReview:   return 'gantt-bar--inreview';
      default:                      return 'gantt-bar--todo';
    }
  }

  // ── Tooltip ─────────────────────────────────────────────
  showTooltip(
    event: MouseEvent,
    type: GanttTooltip['type'],
    title: string,
    status: string,
    startDate: string | null,
    endDate: string | null,
    extra?: GanttTooltipExtra,
  ): void {
    this.tooltip.set({ type, title, status, startDate, endDate, ...extra, ...tooltipPosition(event) });
  }

  moveTooltip(event: MouseEvent): void {
    const tip = this.tooltip();
    if (tip) this.tooltip.set({ ...tip, ...tooltipPosition(event) });
  }

  hideTooltip(): void {
    this.tooltip.set(null);
  }

  /** Tooltip details of an action bar: assignees, actual dates (A-1), sub-items (A-2). */
  actionTooltipExtra(action: ActionItem): GanttTooltipExtra {
    return {
      progress: action.progress,
      priority: action.priorityLabel,
      assignees: action.assignees.map(a => a.fullName),
      actualStartDate: action.actualStartDate,
      actualEndDate: action.actualEndDate,
      varianceDays: action.actualEndVarianceDays,
      subItemCount: action.subItemCount,
      subItemDoneCount: action.subItemDoneCount,
    };
  }
}

/** Due date ascending; equal or missing due dates keep their loaded order. */
function byDueDate(items: ActionItem[]): ActionItem[] {
  const time = (a: ActionItem) => (a.dueDate ? new Date(a.dueDate).getTime() : Number.POSITIVE_INFINITY);
  return items.map((a, i) => ({ a, i }))
    .sort((x, y) => (time(x.a) - time(y.a)) || (x.i - y.i))
    .map(x => x.a);
}

/** Next to the pointer, flipped when it would leave the window. */
function tooltipPosition(event: MouseEvent): { x: number; y: number } {
  const offset = 14;
  const tw = 280; // approx tooltip width
  const th = 200; // approx tooltip height
  const x = (event.clientX + offset + tw > window.innerWidth)
    ? event.clientX - tw - offset
    : event.clientX + offset;
  const y = (event.clientY + offset + th > window.innerHeight)
    ? event.clientY - th - offset
    : event.clientY + offset;
  return { x, y };
}
