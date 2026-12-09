import {
  AfterViewInit, ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, OnInit, afterNextRender, computed,
  effect, inject, input, output, signal, untracked, viewChild,
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { CdkDrag, CdkDragEnd, CdkDragMove } from '@angular/cdk/drag-drop';
import { forkJoin } from 'rxjs';

import { MilestoneService } from '../../services/milestone.service';
import { ActionItemService } from '../../../../core/services/action-item.service';
import { ProjectPeopleService } from '../../../../services/project-people.service';
import { WorkspaceCalendarRules, WorkspaceCalendarService } from '../../../../services/workspace-calendar.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ProjectResponse } from '../../models/project.models';
import { MilestoneResponse } from '../../models/milestone.models';
import { ActionItem, ActionStatus } from '../../../../core/models/action-item.model';
import { PersonOption } from '../../../../models/project-people.model';
import { varianceLabel, todayInTimeZone } from '../../../../shared/utils/actual-dates.util';
import { loadAllActionItems } from '../../../../shared/utils/load-all-pages.util';
import { userListOptions } from '../../../../shared/utils/project-people.util';
import { SubItemCountComponent } from '../../../../shared/components/sub-item-count/sub-item-count.component';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PlanningPeriodService } from '../../../../services/planning-period.service';
import { ProjectDependencyService } from '../../../../services/project-dependency.service';
import { ProjectPlanningPeriod } from '../../../../models/planning-period.model';
import { isShadedOnGantt } from '../../../../shared/utils/planning-period-rules.util';
import { showErrorHere } from '../../../../core/http/server-reason';
import { addDays } from '../../../../shared/utils/work-calendar.util';
import {
  DaySpan, DragBounds, EVERY_DAY_WORKS, GANTT_ZOOMS, GanttScale, GanttZoom, NEW_ITEM_WORKING_DAYS, NEW_MILESTONE_WORKING_DAYS,
  PlannedSpan, barGeometry, barStyle, dayAtFraction, dayLabel, dragDays, dragMove, dragResizeEnd, dragResizeStart, ganttScale,
  headerTicks, nonWorkingBands, pinsOf, placeNew, shortDayLabel, toDay, todayPosition,
  ArrowSegment, arrowPath, arrowSegments, periodBands,
} from './gantt-layout.util';
import { BarKey, GanttDrag, GanttDropTarget, GanttPanelTarget, GanttTooltip, GanttTooltipExtra } from './gantt.model';
import { GanttPanelComponent, GanttPanelSaved } from './gantt-panel/gantt-panel.component';

const ZOOM_STORAGE_KEY = 'ku-gantt-zoom';
const ZOOM_LABELS: Record<GanttZoom, string> = { week: 'Week', month: 'Month', quarter: 'Quarter' };
/** A drag starts after this many pixels (mouse / pen) — less is a click. */
const DRAG_THRESHOLD_PX = 4;
/** On touch a bar is picked up by holding it this long; a quick swipe scrolls the chart. */
const TOUCH_HOLD_MS = 300;
const TOUCH_SLOP_PX = 8;

/** A new milestone or item before it is saved. */
interface NewBar {
  kind: 'milestone' | 'item';
  milestoneId: string | null;
  span: PlannedSpan;
}

/**
 * The project's Gantt chart — the project page's default view (WO-2026-11 P-3).
 *
 * One row per milestone (the General one like any other), expandable to its action items
 * with their sub-item progress; the project's items without a milestone below. Non-working
 * days are shaded from the project's calendar (`GET /projects/:id/calendar` — never a
 * workspace route), today is marked, and the chart zooms by week, month or quarter. Each bar
 * shows the planned dates, the baseline as a thin ghost when there is one, the actual dates
 * as an overlay, and a mark for records added after approval.
 *
 * WO-2026-12 F-4: Freeze planning periods that apply to the project are shaded (hatched) and
 * named under the legend (`GET /projects/:id/planning-periods`, the calendar's window); the
 * dependencies between two of the project's milestones are drawn as arrows (from the list the
 * Dependencies block loaded — `ProjectDependencyService.latest`; aria-hidden: the block lists
 * them in words). The arrows' x comes from `arrowPath` (pure); their y is measured from the
 * milestone bars, so they are not printed.
 *
 * Changes (each offered only where the server would accept it — every control follows a flag):
 *  - a palette (Milestone, Action item — CDK drag and drop, or press it) adds a draft;
 *  - a bar is moved by dragging it and resized by its ends (pointer events), snapped to working
 *    days and kept inside its parent; a milestone also keeps the items that would not move with it;
 *  - nothing is saved on a drop or a drag: the details panel opens with the new values and
 *    saves on Save; Cancel puts the bar back. One change at a time.
 */
@Component({
  selector: 'app-project-gantt',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, RouterLink, CdkDrag, SubItemCountComponent, ConfirmDialogComponent, GanttPanelComponent],
  templateUrl: './project-gantt.component.html',
  styleUrl: './project-gantt.component.scss',
})
export class ProjectGanttComponent implements OnInit, AfterViewInit {
  private readonly milestoneService = inject(MilestoneService);
  private readonly actionService = inject(ActionItemService);
  private readonly peopleSvc = inject(ProjectPeopleService);
  private readonly calendarSvc = inject(WorkspaceCalendarService);
  private readonly periodSvc = inject(PlanningPeriodService);
  private readonly dependencySvc = inject(ProjectDependencyService);
  private readonly permState = inject(PermissionStateService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly host = inject(ElementRef<HTMLElement>);

  readonly project = input.required<ProjectResponse>();
  /** "Actions done" (the project stats' `progress`, the dashboards' figure — WO-2026-15 PC-1 step 2), shown in the project bar's tooltip. */
  readonly completionRate = input<number | null | undefined>(null);
  /** The page's Edit Project drawer is open (the project bar waits for it). */
  readonly projectEditOpen = input(false);

  /** A milestone or item was saved (the page refreshes its banner, history and stats). */
  readonly changed = output<void>();
  /** Open the page's Edit Project drawer — with the dates a resized project bar proposes, or as it is. */
  readonly editProject = output<{ start: string; end: string } | null>();

  private readonly scroller = viewChild<ElementRef<HTMLElement>>('scroller');
  private readonly trackRef = viewChild<ElementRef<HTMLElement>>('trackRef');
  private readonly bodyRef = viewChild<ElementRef<HTMLElement>>('bodyRef');
  private readonly panelRef = viewChild(GanttPanelComponent);
  private readonly discardDialog = viewChild<ConfirmDialogComponent>('discardDialog');

  // ── Data ────────────────────────────────────────────────
  readonly loading = signal(false);
  readonly loadFailed = signal(false);
  readonly milestones = signal<MilestoneResponse[]>([]);
  readonly actions = signal<ActionItem[]>([]);
  readonly actionTotal = signal(0);
  readonly calendar = signal<WorkspaceCalendarRules | null>(null);
  readonly assignableUsers = signal<PersonOption[] | null>(null);
  /** F-4: the planning periods that apply to the project (the calendar's window). */
  readonly periods = signal<ProjectPlanningPeriod[]>([]);
  readonly periodsFailed = signal<string | null>(null);
  readonly missingActionCount = computed(() => Math.max(0, this.actionTotal() - this.actions().length));

  // ── Permissions and flags (each control follows the server) ──
  private readonly permissions = toSignal(this.permState.permissions$, { initialValue: [] });
  private can(area: string, action: string): boolean {
    this.permissions();
    return this.permState.hasPermission(area, action);
  }

  /** P-4: the caller may add / change / remove milestones and items now (manage right, open project). */
  readonly canManageItems = computed(() => !!this.project().canManageItems);
  /** Palette and Add: `canManageItems` + the POST's policy. */
  readonly canAddMilestone = computed(() => this.canManageItems() && this.can('Milestones', 'Create'));
  readonly canAddItem = computed(() => this.canManageItems() && this.can('ActionItems', 'Create'));
  /** Item 7: moving a milestone's items needs the items' edit policy. */
  readonly canMoveItems = computed(() => this.can('ActionItems', 'Edit'));
  /** A manager of a closed project sees why nothing can be added. */
  readonly lockedNote = computed(() => (this.project().canManage && !this.canManageItems() ? this.project().itemsLockedReason ?? null : null));
  /** The header Edit's rule: the project bar opens the Edit Project drawer. */
  readonly canEditProject = computed(() => this.canManageItems() && this.can('Projects', 'Edit'));

  // ── Calendar, scale ─────────────────────────────────────
  readonly rules = computed(() => this.calendar()?.rules ?? null);
  private readonly workRules = computed(() => this.rules() ?? EVERY_DAY_WORKS);
  readonly today = computed(() => todayInTimeZone(this.calendar()?.calendar.timeZoneId));
  readonly zoom = signal<GanttZoom>(readZoom());
  readonly zooms = GANTT_ZOOMS;
  readonly zoomLabels = ZOOM_LABELS;
  readonly collapsed = signal<ReadonlySet<string>>(new Set());

  readonly projectSpan = computed<DaySpan>(() => {
    const p = this.project();
    const start = toDay(p.plannedStartDate) ?? this.today();
    return { start, end: toDay(p.plannedEndDate) ?? start };
  });

  readonly scale = computed<GanttScale>(() => ganttScale(this.zoom(), this.projectSpan(), [
    ...this.milestones().map(m => ({ start: toDay(m.plannedStartDate), end: toDay(m.plannedDueDate) })),
    ...this.actions().map(a => ({ start: toDay(a.startDate), end: toDay(a.dueDate) })),
    ...this.milestones().map(m => ({ start: toDay(m.baselinePlannedStartDate), end: toDay(m.baselinePlannedDueDate) })),
    ...this.actions().map(a => ({ start: toDay(a.baselineStartDate), end: toDay(a.baselineDueDate) })),
    ...(this.draft() ? [{ start: this.draft()!.span.start, end: this.draft()!.span.end }] : []),
    ...(this.newBar() ? [{ start: this.newBar()!.span.start, end: this.newBar()!.span.end }] : []),
  ], this.today()));

  readonly ticks = computed(() => headerTicks(this.scale()));
  readonly bands = computed(() => {
    const cal = this.calendar();
    return nonWorkingBands(this.scale(), this.rules(), d => !!cal?.covers(d),
      d => cal?.rules.resolve(d).exception?.name ?? null);
  });
  readonly todayLeft = computed(() => todayPosition(this.scale(), this.today()));

  // ── F-4: freeze periods, dependency arrows ──────────────
  /** Freeze periods only (Information periods are for the roadmap). */
  private readonly freezePeriods = computed(() => this.periods().filter(p => isShadedOnGantt(p.kind)));
  readonly freezeBands = computed(() => periodBands(this.scale(), this.freezePeriods()));
  /** The freeze periods in view, in words (under the legend; the bands themselves are aria-hidden). */
  readonly freezeInView = computed(() => {
    const first = fromDay(this.scale().startDay);
    const last = fromDay(this.scale().endDay);
    return this.freezePeriods().filter(p => p.startDate <= last && p.endDate >= first)
      .map(p => `${p.name} (${p.startDate === p.endDate ? dayLabel(p.startDate) : `${dayLabel(p.startDate)} – ${dayLabel(p.endDate)}`})`);
  });
  /** Links between two of this project's milestones, from the list the Dependencies block loaded. */
  readonly insideLinks = computed(() => {
    const l = this.dependencySvc.latest();
    return l && l.projectId === this.project().id ? l.inside : [];
  });
  /** The vertical centre of each milestone bar in the chart body (px), measured after layout. */
  private readonly barCentres = signal<ReadonlyMap<string, number>>(new Map());
  readonly arrows = computed(() => {
    const centres = this.barCentres();
    const byId = new Map(this.milestones().map(m => [m.id, m]));
    const out: { id: string; segments: ArrowSegment[]; toX: number; y2: number; conflict: boolean }[] = [];
    for (const d of this.insideLinks()) {
      const pId = d.predecessor.milestoneId;
      const sId = d.successor.milestoneId;
      const p = pId ? byId.get(pId) : undefined;
      const s = sId ? byId.get(sId) : undefined;
      const y1 = pId ? centres.get(pId) : undefined;
      const y2 = sId ? centres.get(sId) : undefined;
      if (!p || !s || y1 === undefined || y2 === undefined) continue;
      const pSpan = this.spanOf('m:' + p.id, p.plannedStartDate, p.plannedDueDate);
      const sSpan = this.spanOf('m:' + s.id, s.plannedStartDate, s.plannedDueDate);
      const path = arrowPath(this.scale(), pSpan?.end, sSpan ? (sSpan.start ?? sSpan.end) : null);
      if (!path) continue;
      out.push({ id: d.id, segments: arrowSegments(path, y1, y2), toX: path.toX, y2, conflict: d.isConflict });
    }
    return out;
  });

  // ── Rows ────────────────────────────────────────────────
  readonly orderedMilestones = computed(() =>
    [...this.milestones()].sort((a, b) => (a.sequenceOrder - b.sequenceOrder) || a.plannedStartDate.localeCompare(b.plannedStartDate)));
  private readonly itemsByMilestone = computed(() => {
    const groups = new Map<string, ActionItem[]>();
    for (const a of this.actions()) {
      if (!a.milestoneId) continue;
      groups.set(a.milestoneId, [...(groups.get(a.milestoneId) ?? []), a]);
    }
    return groups;
  });
  readonly itemsWithoutMilestone = computed(() => this.actions().filter(a => !a.milestoneId));
  readonly generalMilestone = computed(() => this.milestones().find(m => m.isGeneral) ?? null);

  itemsOf(milestoneId: string): ActionItem[] {
    return this.itemsByMilestone().get(milestoneId) ?? [];
  }

  isCollapsed(id: string): boolean {
    return this.collapsed().has(id);
  }

  toggleRow(id: string): void {
    this.collapsed.update(s => { const n = new Set(s); n.has(id) ? n.delete(id) : n.add(id); return n; });
  }

  expandAll(): void { this.collapsed.set(new Set()); }
  collapseAll(): void { this.collapsed.set(new Set(this.milestones().map(m => m.id))); }
  readonly allExpanded = computed(() => this.collapsed().size === 0);

  // ── Drafts: a moved bar, a new bar, the panel ───────────
  /** A bar shown at proposed dates (dragged, or typed in the panel). */
  readonly draft = signal<{ key: BarKey; span: PlannedSpan } | null>(null);
  readonly newBar = signal<NewBar | null>(null);
  readonly panel = signal<GanttPanelTarget | null>(null);
  /** The panel is re-created for each record (its forms read their values once). */
  readonly panelTargets = computed(() => { const p = this.panel(); return p ? [p] : []; });
  readonly drag = signal<GanttDrag | null>(null);
  readonly paletteTarget = signal<GanttDropTarget | null>(null);
  /** The hint beside the pointer while a chip is dragged (fixed: the page must not move under the pointer). */
  readonly paletteHint = signal<{ x: number; y: number; text: string } | null>(null);
  readonly liveMessage = signal('');
  readonly tooltip = signal<GanttTooltip | null>(null);
  /** The project bar waits for the page's drawer after its ends were dragged. */
  private projectDraftPending = false;
  private suppressClick = false;
  private returnFocusTo: HTMLElement | null = null;
  private pendingOpen: (() => void) | null = null;
  private holdTimer: ReturnType<typeof setTimeout> | null = null;
  private paletteDragged = false;

  /** One change at a time: nothing else is dragged or added while the panel is open. */
  readonly busy = computed(() => !!this.panel() || this.projectEditOpen());

  readonly varianceLabel = varianceLabel;
  readonly shortDayLabel = shortDayLabel;
  readonly ActionStatus = ActionStatus;

  constructor() {
    // F-4: measure the milestone bars for the arrows when rows, zoom or links change, and when
    // the chart body changes size (rows load, wrap, collapse).
    effect(() => {
      this.insideLinks(); this.milestones(); this.actions(); this.collapsed(); this.zoom();
      untracked(() => afterNextRender(() => this.measureBars(), { injector: this.injector }));
    });
    effect(onCleanup => {
      const body = this.bodyRef()?.nativeElement;
      if (!body || typeof ResizeObserver === 'undefined') return;
      const observer = new ResizeObserver(() => this.measureBars());
      observer.observe(body);
      onCleanup(() => observer.disconnect());
    });
    // The page's Edit drawer closed (saved or cancelled): the project bar shows the project again.
    effect(() => {
      const open = this.projectEditOpen();
      untracked(() => {
        if (!open && this.projectDraftPending) {
          this.projectDraftPending = false;
          if (this.draft()?.key === this.projectKey()) this.draft.set(null);
        }
      });
    });
  }

  ngOnInit(): void {
    this.load();
  }

  ngAfterViewInit(): void {
    // While a bar is being dragged by touch, the page must not scroll (non-passive on purpose).
    const el = this.host.nativeElement as HTMLElement;
    const stopScroll = (e: TouchEvent) => { if (this.drag()?.active) e.preventDefault(); };
    el.addEventListener('touchmove', stopScroll, { passive: false });
    this.destroyRef.onDestroy(() => el.removeEventListener('touchmove', stopScroll));
  }

  // ── Loading ─────────────────────────────────────────────
  private load(focusKey?: BarKey): void {
    const projectId = this.project().id;
    this.loading.set(this.milestones().length === 0 && this.actions().length === 0);
    this.loadFailed.set(false);
    forkJoin({
      milestones: this.milestoneService.getByProject(projectId),
      actions: loadAllActionItems(this.actionService, { projectId }),
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ milestones, actions }) => {
          this.milestones.set(milestones.data ?? []);
          this.actions.set(actions.items);
          this.actionTotal.set(actions.totalCount);
          this.loading.set(false);
          this.loadCalendar();
          if (focusKey) this.focusBar(focusKey);
          else if (this.firstLoad) afterNextRender(() => this.scrollToDay(this.projectSpan().start), { injector: this.injector });
          this.firstLoad = false;
        },
        error: () => {
          this.loadFailed.set(true);
          this.loading.set(false);
        },
      });
  }

  /** The project's calendar for the days the chart can show (the widest zoom), through the project. */
  private loadCalendar(): void {
    const wide = ganttScale('quarter', this.projectSpan(), [
      ...this.milestones().map(m => ({ start: toDay(m.plannedStartDate), end: toDay(m.plannedDueDate) })),
      ...this.actions().map(a => ({ start: toDay(a.startDate), end: toDay(a.dueDate) })),
    ], todayInTimeZone(null));
    const from = addDays(fromDay(wide.startDay), -31);
    let to = addDays(fromDay(wide.endDay), 366);
    if (dayCount(from, to) > 3600) to = addDays(from, 3600);
    this.calendarSvc.getViaProject(this.project().id, { from, to })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(rules => this.calendar.set(rules));
    this.loadPeriods(from, to);
  }

  /** F-4: the planning periods for the same window (the route's policy is Projects.View). */
  private loadPeriods(from: string, to: string): void {
    if (!this.can('Projects', 'View')) return;
    this.periodSvc.forProject(this.project().id, { from, to })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: r => { this.periods.set(r.data ?? []); this.periodsFailed.set(null); },
        error: err => this.periodsFailed.set(showErrorHere(err) ?? 'The planning periods could not be loaded.'),
      });
  }

  /** F-4: the vertical centre of each milestone bar, relative to the chart body. */
  private measureBars(): void {
    const body = this.bodyRef()?.nativeElement;
    if (!body || this.insideLinks().length === 0) return;
    const top = body.getBoundingClientRect().top;
    const next = new Map<string, number>();
    body.querySelectorAll<HTMLElement>('[data-bar-key^="m:"]').forEach(el => {
      const r = el.getBoundingClientRect();
      next.set((el.dataset['barKey'] ?? '').slice(2), Math.round((r.top - top + r.height / 2) * 10) / 10);
    });
    const cur = this.barCentres();
    if (cur.size === next.size && [...next].every(([k, v]) => cur.get(k) === v)) return;
    this.barCentres.set(next);
  }

  private loadAssignees(): void {
    if (this.assignableUsers() !== null) return;
    this.peopleSvc.assignableUsers(this.project().id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: r => this.assignableUsers.set(userListOptions(r.data)),
      error: () => this.assignableUsers.set([]),
    });
  }

  // ── Zoom, scrolling ─────────────────────────────────────
  setZoom(zoom: GanttZoom): void {
    this.zoom.set(zoom);
    try { localStorage.setItem(ZOOM_STORAGE_KEY, zoom); } catch { /* not remembered */ }
  }

  /** On the first load the chart opens at the project's start (not at the start of the zoom's first unit). */
  private firstLoad = true;

  private scrollToDay(day: string): void {
    const scroller = this.scroller()?.nativeElement;
    const track = this.trackRef()?.nativeElement;
    if (!scroller || !track) return;
    const s = this.scale();
    const frac = Math.max(0, (Date.parse(day + 'T00:00:00Z') / 86_400_000 - s.startDay) / s.days);
    scroller.scrollLeft = Math.max(0, track.offsetWidth * frac - 24);
  }

  scrollToToday(): void {
    const scroller = this.scroller()?.nativeElement;
    const track = this.trackRef()?.nativeElement;
    const left = this.todayLeft();
    if (!scroller || !track || left === null) return;
    const x = track.offsetLeft + track.offsetWidth * left / 100;
    scroller.scrollTo({ left: Math.max(0, x - scroller.clientWidth / 2), behavior: 'smooth' });
  }

  // ── Spans (with drafts) ─────────────────────────────────
  projectKey(): BarKey { return 'p:' + this.project().id; }

  spanOf(key: BarKey, start: string | null | undefined, end: string | null | undefined): PlannedSpan | null {
    const d = this.draft();
    if (d && d.key === key) return d.span;
    const e = toDay(end);
    return e ? { start: toDay(start), end: e } : null;
  }

  barStyleFor(span: PlannedSpan | null): Record<string, string> {
    return barStyle(span ? barGeometry(this.scale(), span.start, span.end) : null);
  }

  styleOf(start: string | null | undefined, end: string | null | undefined): Record<string, string> {
    return barStyle(barGeometry(this.scale(), start, end));
  }

  isDrafted(key: BarKey): boolean {
    return this.draft()?.key === key;
  }

  milestoneSpan(m: MilestoneResponse): DaySpan {
    return { start: toDay(m.plannedStartDate)!, end: toDay(m.plannedDueDate)! };
  }

  /** An item's actual dates as an overlay: start → end, or start → today while it is open (A-1). */
  actualSpan(a: ActionItem): { start: string; end: string; open: boolean } | null {
    const start = toDay(a.actualStartDate);
    if (!start) return null;
    const end = toDay(a.actualEndDate);
    if (end) return { start, end: end < start ? start : end, open: false };
    const closed = a.statusCode === ActionStatus.Done || a.statusCode === ActionStatus.Cancelled || a.statusCode === ActionStatus.Deferred;
    if (closed) return null;
    const today = this.today();
    return { start, end: today < start ? start : today, open: true };
  }

  // ── Flags per bar ───────────────────────────────────────
  /** An item's planned dates move by dragging: `!plannedDatesFrozen` (per caller) + the PUT's policy. */
  itemDraggable(a: ActionItem): boolean {
    return !this.busy() && !a.isDeleted && a.plannedDatesFrozen !== true && this.can('ActionItems', 'Edit');
  }

  /** A milestone's: the PUT's rule — the project's `canManageItems`, i.e. not `plannedDatesFrozen`. */
  readonly milestoneDraggable = computed(() => !this.busy() && this.canManageItems() && !this.project().plannedDatesFrozen);

  /** The project's ends: managers on Draft / Active / On Hold with `Projects.Edit` (the header Edit's rule). */
  readonly projectResizable = computed(() => !this.busy() && this.canEditProject() && !this.project().plannedDatesFrozen);

  // ── Labels for screen readers and tooltips ──────────────
  private range(span: PlannedSpan | null): string {
    if (!span) return 'no planned dates';
    const wd = span.start ? this.workRules().workingDaysBetween(span.start, span.end) : null;
    return span.start
      ? `planned ${dayLabel(span.start)} to ${dayLabel(span.end)}${wd !== null && this.rules() ? `, ${wd} working ${wd === 1 ? 'day' : 'days'}` : ''}`
      : `planned end ${dayLabel(span.end)}`;
  }

  milestoneLabel(m: MilestoneResponse): string {
    const span = this.spanOf('m:' + m.id, m.plannedStartDate, m.plannedDueDate);
    const parts = [`Milestone ${m.milestoneCode} ${m.name}${m.isGeneral ? ' (General)' : ''}`, this.range(span),
      `${m.statusLabel}, ${m.completionPercentage}% complete`];
    const marks = milestoneMarks(m);   // WO-2026-12 F-1
    if (marks) parts.push(marks.toLowerCase());
    if (m.baselinePlannedDueDate) parts.push(`baseline ${shortDayLabel(toDay(m.baselinePlannedStartDate) ?? toDay(m.baselinePlannedDueDate)!)} to ${shortDayLabel(toDay(m.baselinePlannedDueDate)!)}`);
    if (m.actualCompletionDate) parts.push(`completed ${shortDayLabel(toDay(m.actualCompletionDate)!)}`);
    if (m.addedAfterBaseline) parts.push('added after approval');
    if (this.isDrafted('m:' + m.id)) parts.push('changed, not saved');
    return parts.join('; ') + '. Press Enter for its details.';
  }

  itemLabel(a: ActionItem): string {
    const span = this.spanOf('i:' + a.id, a.startDate, a.dueDate);
    const parts = [`Action item ${a.actionId} ${a.title}`, this.range(span), `${a.statusLabel}, ${a.progress}%`];
    if (a.subItemCount) parts.push(`sub-items ${a.subItemDoneCount ?? 0} of ${a.subItemCount} done`);
    if (a.baselineDueDate) parts.push(`baseline ${shortDayLabel(toDay(a.baselineStartDate) ?? toDay(a.baselineDueDate)!)} to ${shortDayLabel(toDay(a.baselineDueDate)!)}`);
    const actual = this.actualSpan(a);
    if (actual) parts.push(actual.open ? `actual start ${shortDayLabel(actual.start)}, in progress` : `actual ${shortDayLabel(actual.start)} to ${shortDayLabel(actual.end)}`);
    if (a.addedAfterBaseline) parts.push('added after approval');
    if (this.isDrafted('i:' + a.id)) parts.push('changed, not saved');
    return parts.join('; ') + '. Press Enter for its details.';
  }

  projectLabel(): string {
    const p = this.project();
    const span = this.spanOf(this.projectKey(), p.plannedStartDate, p.plannedEndDate);
    const parts = [`Project ${p.projectCode} ${p.name}`, this.range(span), p.statusLabel];
    if (p.hasBaseline && p.baselinePlannedEndDate) parts.push(`baseline ${shortDayLabel(toDay(p.baselinePlannedStartDate) ?? toDay(p.baselinePlannedEndDate)!)} to ${shortDayLabel(toDay(p.baselinePlannedEndDate)!)}`);
    return parts.join('; ') + (this.canEditProject() ? '. Press Enter to edit the project.' : '.');
  }

  itemBarClass(a: ActionItem): string {
    switch (a.statusCode) {
      case ActionStatus.Done:       return 'gantt-bar--done';
      case ActionStatus.Overdue:    return 'gantt-bar--overdue';
      case ActionStatus.InProgress: return 'gantt-bar--inprogress';
      case ActionStatus.InReview:   return 'gantt-bar--inreview';
      default:                      return 'gantt-bar--todo';
    }
  }

  // ── Opening the panel ───────────────────────────────────
  openMilestone(m: MilestoneResponse, trigger?: HTMLElement): void {
    if (this.consumeSuppressedClick()) return;
    this.whenFree(() => {
      this.returnFocusTo = trigger ?? null;
      this.panel.set({ kind: 'milestone', milestone: m, fromDrag: false, barKey: 'm:' + m.id,
        movableItemCount: this.movableCount(m) });
    });
  }

  openItem(a: ActionItem, trigger?: HTMLElement): void {
    if (this.consumeSuppressedClick()) return;
    this.whenFree(() => {
      this.returnFocusTo = trigger ?? null;
      this.loadAssignees();
      this.panel.set({ kind: 'item', item: a, fromDrag: false, barKey: 'i:' + a.id });
    });
  }

  onProjectBar(): void {
    if (this.consumeSuppressedClick()) return;
    if (this.canEditProject() && !this.busy()) this.editProject.emit(null);
  }

  /** Item 7: the milestone's items that would move with it (the caller may change their dates and edit items). */
  private movableCount(m: MilestoneResponse): number {
    if (!this.canMoveItems()) return 0;
    return this.itemsOf(m.id).filter(a => a.plannedDatesFrozen !== true).length;
  }

  private consumeSuppressedClick(): boolean {
    if (!this.suppressClick) return false;
    this.suppressClick = false;
    return true;
  }

  /** With unsaved changes in the panel, ask before replacing them. */
  private whenFree(action: () => void): void {
    const panel = this.panelRef();
    if (this.panel() && panel?.isDirty()) {
      this.pendingOpen = () => { this.closePanel(false); action(); };
      this.discardDialog()?.open();
      return;
    }
    if (this.panel()) this.closePanel(false);
    action();
  }

  onDiscardAnswer(discard: boolean): void {
    const next = this.pendingOpen;
    this.pendingOpen = null;
    if (discard && next) next();
    else if (!discard) afterNextRender(() => this.panelRef()?.focusHeading(), { injector: this.injector });
  }

  /** Cancel / Esc / close: ask first when there are unsaved changes. */
  onPanelCloseRequested(): void {
    if (this.panelRef()?.isDirty()) {
      this.pendingOpen = () => this.closePanel(true);
      this.discardDialog()?.open();
      return;
    }
    this.closePanel(true);
  }

  /** Cancel: the changes are discarded at once and the bar goes back. */
  onPanelCancelled(): void {
    this.liveMessage.set('Cancelled: nothing was saved.');
    this.closePanel(true);
  }

  /** Close: the draft is discarded and the bar goes back; focus returns to where the change began. */
  private closePanel(restoreFocus: boolean): void {
    const key = this.panel()?.barKey;
    this.panel.set(null);
    this.draft.set(null);
    this.newBar.set(null);
    if (!restoreFocus) return;
    const target = this.returnFocusTo;
    this.returnFocusTo = null;
    afterNextRender(() => {
      const el = (target && document.contains(target) ? target : null) ?? (key ? this.barElement(key) : null);
      el?.focus();
    }, { injector: this.injector });
  }

  onPanelDates(dates: { start: string | null; due: string }): void {
    const p = this.panel();
    if (!p || !dates.due) return;
    const span: PlannedSpan = { start: dates.start || null, end: dates.due };
    if (p.barKey.startsWith('new-')) {
      const nb = this.newBar();
      if (nb) this.newBar.set({ ...nb, span });
      return;
    }
    const current = p.kind === 'milestone'
      ? this.spanOf(p.barKey, p.milestone?.plannedStartDate, p.milestone?.plannedDueDate)
      : this.spanOf(p.barKey, p.item?.startDate, p.item?.dueDate);
    const original = p.kind === 'milestone'
      ? { start: toDay(p.milestone?.plannedStartDate), end: toDay(p.milestone?.plannedDueDate) }
      : { start: toDay(p.item?.startDate), end: toDay(p.item?.dueDate) };
    if (span.start === original.start && span.end === original.end) {
      if (this.draft()?.key === p.barKey) this.draft.set(null);
    } else if (!current || current.start !== span.start || current.end !== span.end) {
      this.draft.set({ key: p.barKey, span });
    }
  }

  onPanelSaved(saved: GanttPanelSaved): void {
    const key = (saved.kind === 'milestone' ? 'm:' : 'i:') + saved.id;
    this.toast.success(saved.kind === 'milestone'
      ? (saved.created ? 'Milestone added.' : 'Milestone saved.')
      : (saved.created ? 'Action item added.' : 'Action item saved.'));
    this.panel.set(null);
    this.newBar.set(null);
    this.returnFocusTo = null;
    this.changed.emit();
    // The draft stays until the reload shows the saved dates (no flicker back).
    this.load(key);
  }

  /** A date-change request was sent: the item's flags change (a request is now pending), so the panel closes and the chart reloads. */
  onRequestSent(): void {
    const key = this.panel()?.barKey;
    this.liveMessage.set("Date-change request sent to the project's managers.");
    this.panel.set(null);
    this.draft.set(null);
    this.returnFocusTo = null;
    this.load(key);
  }

  private focusBar(key: BarKey): void {
    this.draft.set(null);
    afterNextRender(() => this.barElement(key)?.focus(), { injector: this.injector });
  }

  private barElement(key: BarKey): HTMLElement | null {
    return (this.host.nativeElement as HTMLElement).querySelector<HTMLElement>(`[data-bar-key="${key}"]`);
  }

  // ── Adding: the palette and the per-row buttons ─────────
  /** "Add" without dragging: starting today (or at the parent's start), the default length. */
  addMilestone(trigger?: HTMLElement): void {
    if (this.paletteDragged) { this.paletteDragged = false; return; }
    if (!this.canAddMilestone() || this.busy()) return;
    this.startNew('milestone', null, this.defaultDay(this.projectSpan()), trigger);
  }

  addItem(milestoneId: string | null, trigger?: HTMLElement): void {
    if (this.paletteDragged) { this.paletteDragged = false; return; }
    if (!this.canAddItem() || this.busy()) return;
    const parent = this.itemParent(milestoneId);
    this.startNew('item', milestoneId, this.defaultDay(parent), trigger);
  }

  private defaultDay(parent: DaySpan): string {
    const today = this.today();
    return today >= parent.start && today <= parent.end ? today : parent.start;
  }

  /** An item's parent: its milestone, or (none) the project — General widens within it for managers. */
  private itemParent(milestoneId: string | null): DaySpan {
    const m = milestoneId ? this.milestones().find(x => x.id === milestoneId) : null;
    return m ? this.milestoneSpan(m) : this.projectSpan();
  }

  private startNew(kind: 'milestone' | 'item', milestoneId: string | null, day: string, trigger?: HTMLElement): void {
    const parent = kind === 'milestone' ? this.projectSpan() : this.itemParent(milestoneId);
    const length = kind === 'milestone' ? NEW_MILESTONE_WORKING_DAYS : NEW_ITEM_WORKING_DAYS;
    const span = placeNew(this.workRules(), day, length, parent);
    if (!span) {
      this.toast.error(kind === 'milestone' ? 'The project has no working day to place a milestone in.' : 'The milestone has no working day to place an action item in.');
      return;
    }
    this.returnFocusTo = trigger ?? null;
    if (kind === 'milestone') {
      const next = this.milestones().length ? Math.max(...this.milestones().map(m => m.sequenceOrder)) + 1 : 1;
      this.newBar.set({ kind, milestoneId: null, span });
      this.panel.set({ kind, fromDrag: true, barKey: 'new-m',
        milestoneInitial: { name: '', sequenceOrder: next, phase: null, plannedStartDate: span.start, plannedDueDate: span.end } });
    } else {
      this.loadAssignees();
      this.newBar.set({ kind, milestoneId, span });
      this.panel.set({ kind, fromDrag: true, barKey: 'new-i',
        itemInitial: { milestoneId, startDate: span.start, dueDate: span.end } });
    }
    this.liveMessage.set(`New ${kind === 'milestone' ? 'milestone' : 'action item'} from ${dayLabel(span.start)} to ${dayLabel(span.end)}. Fill it in and save it in the panel.`);
  }

  /** The row a new item is shown in: its milestone, the General one, or a row of its own. */
  newItemMilestoneId(): string | null {
    const nb = this.newBar();
    if (!nb || nb.kind !== 'item') return null;
    return nb.milestoneId ?? this.generalMilestone()?.id ?? null;
  }

  // ── Palette drag (CDK) ──────────────────────────────────
  onPaletteMoved(kind: 'milestone' | 'item', event: CdkDragMove): void {
    const { x, y } = event.pointerPosition;
    this.paletteTarget.set(this.dropTargetAt(kind, x, y));
    const text = this.paletteTarget()?.text ?? 'Drop it on the timeline.';
    this.paletteHint.set({ x: Math.min(x + 16, window.innerWidth - 320), y: y + 18, text });
    this.liveMessage.set(text);
  }

  onPaletteEnded(kind: 'milestone' | 'item', event: CdkDragEnd): void {
    const target = this.dropTargetAt(kind, event.dropPoint.x, event.dropPoint.y);
    event.source.reset();
    this.paletteTarget.set(null);
    this.paletteHint.set(null);
    this.paletteDragged = event.distance.x !== 0 || event.distance.y !== 0;
    // The click that follows a drag must not add a second draft.
    setTimeout(() => { this.paletteDragged = false; }, 0);
    if (!target || !target.span) { this.liveMessage.set('Nothing added: drop it on the timeline.'); return; }
    if (kind === 'milestone') this.startNewAt('milestone', null, target.span.start);
    else this.startNewAt('item', target.milestoneId, target.span.start);
  }

  private startNewAt(kind: 'milestone' | 'item', milestoneId: string | null, start: string): void {
    if (this.busy() || !(kind === 'milestone' ? this.canAddMilestone() : this.canAddItem())) return;
    this.startNew(kind, milestoneId, start);
  }

  /** What a chip dropped at (x, y) becomes: the day under it, and for an item the milestone row it is over. */
  dropTargetAt(kind: 'milestone' | 'item', x: number, y: number): GanttDropTarget | null {
    const track = this.trackRef()?.nativeElement;
    const timeline = this.scroller()?.nativeElement;
    if (!track || !timeline) return null;
    const box = timeline.getBoundingClientRect();
    if (x < box.left || x > box.right || y < box.top || y > box.bottom) return null;
    const rect = track.getBoundingClientRect();
    const day = dayAtFraction(this.scale(), (x - rect.left) / rect.width);
    if (kind === 'milestone') {
      const span = placeNew(this.workRules(), day, NEW_MILESTONE_WORKING_DAYS, this.projectSpan());
      return { kind, milestoneId: null, span, text: span ? `Release to add a milestone from ${dayLabel(span.start)} to ${dayLabel(span.end)}.` : 'The project has no working day here.' };
    }
    const row = document.elementsFromPoint(x, y)
      .map(el => (el as HTMLElement).closest?.('[data-milestone-row]') as HTMLElement | null)
      .find(el => !!el && timeline.contains(el)) ?? null;
    const milestoneId = row?.getAttribute('data-milestone-row') || null;
    const m = milestoneId ? this.milestones().find(x => x.id === milestoneId) : null;
    const span = placeNew(this.workRules(), day, NEW_ITEM_WORKING_DAYS, this.itemParent(m?.id ?? null));
    const where = m ? `to ${m.milestoneCode} ${m.name}` : "without a milestone (it goes into the project's General milestone)";
    return { kind, milestoneId: m?.id ?? null, span,
      text: span ? `Release to add an action item ${where}, from ${dayLabel(span.start)} to ${dayLabel(span.end)}.` : 'No working day here.' };
  }

  isDropRow(milestoneId: string | null): boolean {
    const t = this.paletteTarget();
    return !!t && t.kind === 'item' && t.milestoneId === milestoneId;
  }

  // ── Dragging bars (pointer events) ──────────────────────
  onBarPointerDown(event: PointerEvent, key: BarKey, mode: 'move' | 'start' | 'end', origin: PlannedSpan | null): void {
    if (!origin || (event.pointerType === 'mouse' && event.button !== 0)) return;
    if (!this.draggable(key, mode)) return;
    event.stopPropagation();
    const track = this.trackRef()?.nativeElement;
    if (!track) return;
    const target = event.currentTarget as HTMLElement;
    target.setPointerCapture?.(event.pointerId);
    this.hideTooltip();
    this.drag.set({
      key, mode, origin, pointerId: event.pointerId, startX: event.clientX, startY: event.clientY, trackWidth: track.getBoundingClientRect().width,
      pointerType: event.pointerType, active: false, span: origin, workingDays: 0,
    });
    if (event.pointerType === 'touch') {
      this.clearHold();
      this.holdTimer = setTimeout(() => {
        const d = this.drag();
        if (d && d.pointerId === event.pointerId && !d.active) {
          this.drag.set({ ...d, active: true });
          this.liveMessage.set('Picked up. Move to change the dates; lift to review them in the panel.');
        }
      }, TOUCH_HOLD_MS);
    }
  }

  onBarPointerMove(event: PointerEvent): void {
    const d = this.drag();
    if (!d || d.pointerId !== event.pointerId) return;
    const dx = event.clientX - d.startX;
    if (!d.active) {
      if (d.pointerType === 'touch') {
        const dy = event.clientY - d.startY;
        if (Math.abs(dx) > TOUCH_SLOP_PX || Math.abs(dy) > TOUCH_SLOP_PX) this.cancelDrag();   // a swipe: let it scroll
        return;
      }
      if (Math.abs(dx) <= DRAG_THRESHOLD_PX) return;
    }
    const days = dragDays(this.scale(), dx, d.trackWidth);
    const bounds = this.boundsFor(d.key, d.mode);
    let span: PlannedSpan;
    let workingDays = 0;
    if (d.mode === 'move') ({ span, workingDays } = dragMove(this.workRules(), d.origin, days, bounds));
    else if (d.mode === 'start') span = dragResizeStart(this.workRules(), d.origin, days, bounds);
    else span = dragResizeEnd(this.workRules(), d.origin, days, bounds);
    this.drag.set({ ...d, active: true, span, workingDays });
    this.draft.set({ key: d.key, span });
  }

  onBarPointerUp(event: PointerEvent): void {
    const d = this.drag();
    if (!d || d.pointerId !== event.pointerId) return;
    this.clearHold();
    this.drag.set(null);
    if (!d.active) return;   // a click: the button's click handler opens the panel
    this.suppressClick = true;
    setTimeout(() => { this.suppressClick = false; }, 0);
    const same = d.span.start === d.origin.start && d.span.end === d.origin.end;
    if (same) { this.draft.set(null); return; }
    this.finishDrag(d);
  }

  onBarPointerCancel(): void {
    this.cancelDrag();
  }

  onContextMenu(event: Event): void {
    if (this.drag()) event.preventDefault();   // a long press on touch must not open the menu
  }

  private cancelDrag(): void {
    this.clearHold();
    const d = this.drag();
    this.drag.set(null);
    if (d && this.draft()?.key === d.key && !this.panel()) this.draft.set(null);
  }

  private clearHold(): void {
    if (this.holdTimer) { clearTimeout(this.holdTimer); this.holdTimer = null; }
  }

  private draggable(key: BarKey, mode: 'move' | 'start' | 'end'): boolean {
    if (key.startsWith('p:')) return mode !== 'move' && this.projectResizable();
    if (key.startsWith('m:')) return this.milestoneDraggable();
    const item = this.actions().find(a => 'i:' + a.id === key);
    return !!item && this.itemDraggable(item);
  }

  /** Where a dragged bar may go (the same bounds the server enforces, and the children that stay). */
  private boundsFor(key: BarKey, mode: 'move' | 'start' | 'end'): DragBounds {
    if (key.startsWith('p:')) {
      const scale = this.scale();
      const pins = pinsOf([
        ...this.milestones().filter(m => !m.isGeneral).map(m => ({ start: toDay(m.plannedStartDate), end: toDay(m.plannedDueDate)! })),
        ...(this.generalMilestone() ? this.itemsOf(this.generalMilestone()!.id).map(a => ({ start: toDay(a.startDate), end: toDay(a.dueDate)! })) : []),
      ], this.projectSpan());
      return { parent: { start: fromDay(scale.startDay), end: fromDay(scale.endDay) }, ...pins };
    }
    if (key.startsWith('m:')) {
      const m = this.milestones().find(x => 'm:' + x.id === key)!;
      const items = this.itemsOf(m.id);
      // Moving: the items that would not move with it stay inside; resizing moves nothing.
      const pinned = mode === 'move' && this.canMoveItems() ? items.filter(a => a.plannedDatesFrozen === true) : items;
      const pins = pinsOf(pinned.map(a => ({ start: toDay(a.startDate), end: toDay(a.dueDate)! })), this.milestoneSpan(m));
      return { parent: this.projectSpan(), ...pins };
    }
    const item = this.actions().find(a => 'i:' + a.id === key)!;
    return { parent: this.itemParent(item.milestoneId) };
  }

  private finishDrag(d: GanttDrag): void {
    const span = d.span;
    const text = span.start ? `${dayLabel(span.start)} to ${dayLabel(span.end)}` : `planned end ${dayLabel(span.end)}`;
    if (d.key.startsWith('p:')) {
      this.projectDraftPending = true;
      this.liveMessage.set(`Project dates proposed: ${text}. Review and save them in the Edit Project panel.`);
      this.editProject.emit({ start: span.start ?? d.origin.start!, end: span.end });
      return;
    }
    this.liveMessage.set(`${d.mode === 'move' ? 'Moved' : 'Resized'} to ${text}. Review and save in the panel, or cancel to put it back.`);
    if (d.key.startsWith('m:')) {
      const m = this.milestones().find(x => 'm:' + x.id === d.key)!;
      const movable = this.movableCount(m);
      this.returnFocusTo = this.barElement(d.key);
      this.panel.set({
        kind: 'milestone', milestone: m, fromDrag: true, barKey: d.key, movableItemCount: movable,
        moveItemsInitially: d.mode === 'move' && movable > 0,
        milestoneInitial: { plannedStartDate: span.start!, plannedDueDate: span.end },
      });
      return;
    }
    const item = this.actions().find(a => 'i:' + a.id === d.key)!;
    this.returnFocusTo = this.barElement(d.key);
    this.loadAssignees();
    this.panel.set({
      kind: 'item', item, fromDrag: true, barKey: d.key,
      itemInitial: { milestoneId: item.milestoneId, startDate: span.start, dueDate: span.end },
    });
  }

  // ── Tooltip (mouse) ─────────────────────────────────────
  showTooltip(event: MouseEvent, type: GanttTooltip['type'], title: string, status: string,
    startDate: string | null, endDate: string | null, extra?: GanttTooltipExtra): void {
    if (this.drag()?.active) return;
    this.tooltip.set({ type, title, status, startDate, endDate, ...extra, ...tooltipPosition(event) });
  }

  moveTooltip(event: MouseEvent): void {
    const tip = this.tooltip();
    if (tip && !this.drag()?.active) this.tooltip.set({ ...tip, ...tooltipPosition(event) });
  }

  hideTooltip(): void {
    this.tooltip.set(null);
  }

  itemTooltipExtra(a: ActionItem): GanttTooltipExtra {
    return {
      progress: a.progress, priority: a.priorityLabel, assignees: a.assignees.map(x => x.fullName),
      actualStartDate: a.actualStartDate, actualEndDate: a.actualEndDate, varianceDays: a.actualEndVarianceDays,
      subItemCount: a.subItemCount, subItemDoneCount: a.subItemDoneCount,
      baselineStart: a.baselineStartDate ?? null, baselineEnd: a.baselineDueDate ?? null, addedAfterBaseline: !!a.addedAfterBaseline,
    };
  }

  milestoneTooltipExtra(m: MilestoneResponse): GanttTooltipExtra {
    return {
      progress: m.completionPercentage, baselineStart: m.baselinePlannedStartDate ?? null, baselineEnd: m.baselinePlannedDueDate ?? null,
      addedAfterBaseline: !!m.addedAfterBaseline, actualEndDate: m.actualCompletionDate ?? null,
      marks: milestoneMarks(m) ?? undefined,   // WO-2026-12 F-1
    };
  }
}

/** WO-2026-12 F-1: "Gate", "Key milestone", both joined by " · ", or null. */
export function milestoneMarks(m: Pick<MilestoneResponse, 'isGate' | 'isKeyMilestone'>): string | null {
  const marks = [m.isGate ? 'Gate' : null, m.isKeyMilestone ? 'Key milestone' : null].filter((x): x is string => !!x);
  return marks.length ? marks.join(' · ') : null;
}

function readZoom(): GanttZoom {
  try {
    const z = localStorage.getItem(ZOOM_STORAGE_KEY);
    return z === 'week' || z === 'month' || z === 'quarter' ? z : 'month';
  } catch {
    return 'month';
  }
}

function fromDay(dayNumber: number): string {
  return new Date(dayNumber * 86_400_000).toISOString().slice(0, 10);
}

function dayCount(from: string, to: string): number {
  return Math.round((Date.parse(to + 'T00:00:00Z') - Date.parse(from + 'T00:00:00Z')) / 86_400_000);
}

/** Next to the pointer, flipped when it would leave the window. */
function tooltipPosition(event: MouseEvent): { x: number; y: number } {
  const offset = 14, tw = 280, th = 220;
  const x = event.clientX + offset + tw > window.innerWidth ? event.clientX - tw - offset : event.clientX + offset;
  const y = event.clientY + offset + th > window.innerHeight ? event.clientY - th - offset : event.clientY + offset;
  return { x, y };
}
