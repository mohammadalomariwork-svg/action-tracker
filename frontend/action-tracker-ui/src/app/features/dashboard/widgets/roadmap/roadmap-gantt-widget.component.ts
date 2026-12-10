import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, effect, inject, signal, untracked,
  viewChild,
} from '@angular/core';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { RoadmapGanttData, RoadmapGroup, RoadmapRow } from '../../../../models/roadmap-widget.model';
import {
  ArrowSegment, arrowSegments, barStyle, shortDayLabel, toDay,
} from '../../../projects/components/project-gantt/gantt-layout.util';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RagBadgeComponent } from '../../shared/rag.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { varianceWords } from '../drill-rows';
import { PortfolioMessageComponent, isReady, plural, readyNote } from '../portfolio/portfolio-parts';
import { splitTickLabel } from '../department/department-view-parts';
import {
  RoadmapBar, RoadmapPeriodBand, dependencyPath, dependencyWords, markKind, monthName, roadmapBar, roadmapPeriodBands, roadmapScale,
  roadmapTicks, todayLine, trackMinWidth,
} from './roadmap-parts';

interface ChartRow {
  row: RoadmapRow;
  bar: RoadmapBar;
  /** The row in words for a screen reader (the bars, marks and arrows are pictures). */
  words: string;
}

interface ChartGroup {
  group: RoadmapGroup;
  rows: ChartRow[];
}

interface Arrow {
  id: string;
  segments: ArrowSegment[];
  toX: number;
  y2: number;
  conflict: boolean;
}

/** More bands than this in the lower header row: it keeps its lines but drops its labels (the upper row still names them). */
const MINOR_LABELS_UP_TO = 30;

/**
 * `roadmap.gantt` (WO-2026-12 W-5) — the office's Active and On Hold projects as bars over the server's months, grouped
 * (`groupBy`) under collapsible headers "N projects · G / A / R". A bar runs from the planned start to the current planned
 * end, coloured by its RAG and filled to **Actions done** (AM-11); under it the baseline (`showBaseline`); on it the gates
 * and key milestones (`showGates`); the Freeze and Information periods of the rows' calendars as bands (`showPeriods`);
 * dependencies between two rows as arrows, a conflict dashed red (`showDependencies`) — the server lists only dependencies
 * whose ends are both rows, so an end the viewer cannot see is neither drawn nor mentioned. Geometry is the project Gantt's
 * (`gantt-layout.util` through `roadmap-parts`); the arrows' y is measured from the rows after layout, like the project
 * Gantt's. Nothing is draggable (W-7); the project name opens the project target, else the project page (F-8).
 */
@Component({
  selector: 'app-roadmap-gantt-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RagBadgeComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Portfolio roadmap" [subtitle]="subtitle()" icon="bi bi-calendar-range">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="The roadmap could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.total === 0) {
          <p class="panel-empty">No project is under way.</p>
        } @else {
          <div class="rm" role="group" [attr.aria-label]="'Portfolio roadmap, ' + monthName(d.rangeFrom) + ' to ' + monthName(d.rangeTo)">
            <div class="rm__scroll" tabindex="0" [attr.aria-label]="'Roadmap chart, scrolls sideways'">
              <div class="rm__chart" [style.min-width]="minWidth()">
                <div class="rm__head" aria-hidden="true">
                  <span class="rm__corner"></span>
                  <div class="rm__scale">
                    <div class="rm__band">
                      @for (t of majors(); track t.left) {
                        <span class="rm__tick rm__tick--split" [style.left.%]="t.left" [style.width.%]="t.width" [attr.title]="t.title"><span>{{ t.head }}</span><span>{{ t.tail }}</span></span>
                      }
                    </div>
                    <div class="rm__band rm__band--minor">
                      @for (t of ticks().bottom; track t.left) {
                        <span class="rm__tick" [style.left.%]="t.left" [style.width.%]="t.width" [attr.title]="t.title">{{ minorLabels() ? t.label : '' }}</span>
                      }
                    </div>
                  </div>
                </div>
                <div class="rm__body" #body>
                  @for (cg of chart(); track cg.group.key) {
                    <div class="rm__group" role="group" [attr.aria-label]="cg.group.label">
                      @if (grouped()) {
                        <h3 class="rm__group-head">
                          <button type="button" class="rm__toggle" [attr.aria-expanded]="!isCollapsed(cg.group.key)"
                                  [attr.aria-controls]="rowsId(cg.group.key)" (click)="toggle(cg.group.key)">
                            <i class="bi" [class.bi-chevron-down]="!isCollapsed(cg.group.key)"
                               [class.bi-chevron-right]="isCollapsed(cg.group.key)" aria-hidden="true"></i>
                            <span class="rm__group-name">{{ cg.group.label }}</span>
                            <span class="rm__group-count"><span class="visually-hidden">, </span>{{ plural(cg.group.count, 'project') }}</span>
                            <span class="rm__mix">
                              <span class="visually-hidden">, {{ mixWords(cg.group) }}</span>
                              <span class="rm__mix-n rm__mix-n--green" aria-hidden="true">{{ cg.group.green }}G</span>
                              <span class="rm__mix-n rm__mix-n--amber" aria-hidden="true">{{ cg.group.amber }}A</span>
                              <span class="rm__mix-n rm__mix-n--red" aria-hidden="true">{{ cg.group.red }}R</span>
                            </span>
                          </button>
                        </h3>
                      }
                      @if (!isCollapsed(cg.group.key)) {
                        <ul class="rm__rows" [id]="rowsId(cg.group.key)">
                          @for (c of cg.rows; track c.row.project.id) {
                            <li class="rm__row">
                              <div class="rm__name">
                                <button type="button" class="row-btn" (click)="openProject(c.row)">{{ c.row.project.name }}</button>
                                <!-- The row's words (below) say all of it to a screen reader. -->
                                <small aria-hidden="true">
                                  <span>{{ c.row.project.code }}</span> · <app-rag-badge [rag]="c.row.project.rag" /> ·
                                  <span [attr.title]="c.row.project.typeLabel">{{ c.row.project.projectType === 2 ? 'S' : 'O' }}</span> ·
                                  <span>{{ c.row.project.actionsDone }}% done</span>
                                </small>
                              </div>
                              <div class="rm__track" aria-hidden="true" [attr.data-rm-row]="c.row.project.id">
                                @for (t of ticks().bottom; track t.left) {
                                  <span class="rm__grid" [style.left.%]="t.left"></span>
                                }
                                @for (p of periods(); track p.id) {
                                  <span class="rm__period" [class.rm__period--freeze]="p.kind === 'freeze'"
                                        [style.left.%]="p.left" [style.width.%]="p.width" [attr.title]="p.title"></span>
                                }
                                @if (today(); as x) { <span class="rm__today" [style.left.%]="x"></span> }
                                @if (c.bar.baseline) { <span class="rm__baseline" [style]="style(c.bar.baseline)"></span> }
                                @if (c.bar.bar) {
                                  <span class="rm__bar" [class]="'rm__bar rm__bar--' + tone(c.row)" [class.is-hold]="c.row.project.statusLabel === 'On Hold'"
                                        [class.cut-start]="c.bar.cutStart" [class.cut-end]="c.bar.cutEnd" [style]="style(c.bar.bar)"
                                        [attr.title]="c.words"></span>
                                  @if (c.bar.fill) {
                                    <span [class]="'rm__fill rm__fill--' + tone(c.row)" [class.cut-start]="c.bar.cutStart" [style]="style(c.bar.fill)"></span>
                                  }
                                } @else {
                                  <span class="rm__none">Outside these months</span>
                                }
                                @for (m of c.bar.marks; track m.mark.id) {
                                  <span class="rm__mark" [class.rm__mark--gate]="m.mark.isGate" [class.rm__mark--key]="m.mark.isKeyMilestone"
                                        [style.left.%]="m.left" [attr.title]="m.title"><span></span></span>
                                }
                              </div>
                              <span class="visually-hidden">{{ c.words }}</span>
                            </li>
                          }
                        </ul>
                      }
                    </div>
                  }
                  @if (arrows().length) {
                    <svg class="rm__arrows" aria-hidden="true" focusable="false">
                      @for (a of arrows(); track a.id) {
                        <g class="rm__arrow" [class.rm__arrow--conflict]="a.conflict">
                          @for (l of a.segments; track $index) {
                            <line [attr.x1]="l.x1 + '%'" [attr.y1]="l.y1" [attr.x2]="l.x2 + '%'" [attr.y2]="l.y2" />
                          }
                          <svg [attr.x]="a.toX + '%'" [attr.y]="a.y2" overflow="visible"><polygon points="0,0 -7,-4 -7,4" /></svg>
                        </g>
                      }
                    </svg>
                  }
                </div>
              </div>
            </div>
            <ul class="rm__legend" aria-hidden="true">
              <li><span class="sw sw--bar"></span>Planned, filled to Actions done</li>
              @if (d.showBaseline) { <li><span class="sw sw--baseline"></span>Baseline</li> }
              @if (d.showGates) {
                <li><span class="sw-mark sw-mark--gate"><span></span></span>Gate</li>
                <li><span class="sw-mark sw-mark--key"><span></span></span>Key milestone</li>
              }
              @if (d.showPeriods) {
                <li><span class="sw sw--freeze"></span>Freeze period</li>
                <li><span class="sw sw--info"></span>Information period</li>
              }
              @if (d.showDependencies) {
                <li><span class="sw-line"></span>Dependency</li>
                <li><span class="sw-line sw-line--conflict"></span>Conflict</li>
              }
              <li><span class="sw sw--today"></span>Today</li>
            </ul>
          </div>
          <p class="panel-foot">
            <span>{{ plural(d.total, 'project') }}
              @if (d.showDependencies) { · {{ plural(d.dependencies.length, 'dependency', 'dependencies') }}@if (conflicts() > 0) {, {{ plural(conflicts(), 'conflict') }}} }
            </span>
          </p>
          @if (periodsInWords(); as w) { <p class="rm__periods">{{ w }}</p> }
          @if (note(); as n) { <app-portfolio-message class="d-block mt-2" [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrls: ['../portfolio/portfolio-table.scss', './roadmap.scss'],
})
export class RoadmapGanttWidgetComponent extends DashboardWidget<RoadmapGanttData> {
  readonly key: WidgetKey = 'roadmap.gantt';
  readonly plural = plural;
  readonly style = barStyle;
  readonly monthName = monthName;

  private readonly injector = inject(Injector);
  private readonly bodyRef = viewChild<ElementRef<HTMLElement>>('body');

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));

  private readonly scale = computed(() => {
    const d = this.data();
    return d?.rangeFrom && d.rangeTo ? roadmapScale(d.zoom ?? 'quarter', d.rangeFrom, d.rangeTo) : null;
  });
  readonly ticks = computed(() => {
    const s = this.scale();
    return s ? roadmapTicks(this.data()?.zoom ?? 'quarter', s) : { top: [], bottom: [] };
  });
  /** The upper labels in two parts ("Q3" + "2027"): the year wraps out of sight where a band is too narrow for it. */
  readonly majors = computed(() => this.ticks().top.map(t => ({ ...t, ...splitTickLabel(t.label) })));
  readonly minorLabels = computed(() => this.ticks().bottom.length <= MINOR_LABELS_UP_TO);
  readonly today = computed(() => {
    const s = this.scale();
    return s ? todayLine(s, this.data()?.asOf) : null;
  });
  /** The chart's smallest width: the name column and the zoom's track (the panel scrolls sideways below it). */
  readonly minWidth = computed(() => {
    const s = this.scale();
    const px = s ? trackMinWidth(this.data()?.zoom ?? 'quarter', s) : 0;
    return px > 0 ? `calc(var(--rm-name) + 10px + ${px}px)` : null;
  });
  readonly periods = computed<RoadmapPeriodBand[]>(() => {
    const s = this.scale();
    const d = this.data();
    return s && d?.showPeriods ? roadmapPeriodBands(s, d.periods ?? []) : [];
  });

  readonly grouped = computed(() => (this.data()?.groupBy ?? 'none') !== 'none');
  private readonly collapsed = signal<ReadonlySet<string>>(new Set());

  readonly chart = computed<ChartGroup[]>(() => {
    const s = this.scale();
    const d = this.data();
    if (!s || !d) return [];
    return (d.groups ?? []).map(group => ({
      group,
      rows: group.rows.map(row => ({ row, bar: roadmapBar(s, row), words: this.words(row, d) })),
    }));
  });

  readonly conflicts = computed(() => (this.data()?.dependencies ?? []).filter(x => x.isConflict).length);

  /** The vertical middle of each row's track in the chart body (px), measured after layout. */
  private readonly centres = signal<ReadonlyMap<string, number>>(new Map());
  /**
   * One arrow per dependency between two different rows, both drawn (not under a collapsed group). A dependency inside one
   * project is told in that row's words only: on a single bar the project Gantt is where it reads.
   */
  readonly arrows = computed<Arrow[]>(() => {
    const s = this.scale();
    const d = this.data();
    const centres = this.centres();
    if (!s || !d?.showDependencies) return [];
    const out: Arrow[] = [];
    for (const dep of d.dependencies ?? []) {
      if (dep.predecessor.projectId === dep.successor.projectId) continue;
      const y1 = centres.get(dep.predecessor.projectId);
      const y2 = centres.get(dep.successor.projectId);
      const path = dependencyPath(s, dep);
      if (y1 === undefined || y2 === undefined || !path) continue;
      out.push({ id: dep.id, segments: arrowSegments(path, y1, y2), toX: path.toX, y2, conflict: dep.isConflict });
    }
    return out;
  });

  readonly periodsInWords = computed(() => {
    const d = this.data();
    if (!d?.showPeriods || !d.periods?.length) return null;
    const day = (iso: string) => { const x = toDay(iso); return x ? shortDayLabel(x) : ''; };
    const words = (kind: 'freeze' | 'information') => d.periods.filter(p => p.kind === kind)
      .map(p => `${p.name} (${day(p.startDate)} – ${day(p.endDate)})`).join('; ');
    const freeze = words('freeze');
    const info = words('information');
    return [freeze && `Freeze periods: ${freeze}.`, info && `Information periods: ${info}.`].filter(Boolean).join(' ');
  });

  readonly subtitle = computed(() => {
    const d = this.data();
    if (!d || !isReady(d)) return 'The office\'s projects over the months ahead';
    const by = d.groupBy === 'department' ? ', by department' : d.groupBy === 'type' ? ', by project type'
      : d.groupBy === 'workspace' ? ', by workspace' : '';
    return `${plural(d.total, 'project')}, ${monthName(d.rangeFrom)} – ${monthName(d.rangeTo)}${by}`;
  });

  constructor() {
    super();
    // Measure the rows for the arrows when the data or the collapsed groups change, and when the chart body changes size.
    effect(() => {
      this.chart(); this.collapsed();
      untracked(() => afterNextRender(() => this.measure(), { injector: this.injector }));
    });
    effect(onCleanup => {
      const body = this.bodyRef()?.nativeElement;
      if (!body || typeof ResizeObserver === 'undefined') return;
      const observer = new ResizeObserver(() => this.measure());
      observer.observe(body);
      onCleanup(() => observer.disconnect());
    });
  }

  isCollapsed(key: string): boolean {
    return this.grouped() && this.collapsed().has(key);
  }

  toggle(key: string): void {
    const next = new Set(this.collapsed());
    if (next.has(key)) next.delete(key); else next.add(key);
    this.collapsed.set(next);
  }

  rowsId(key: string): string {
    return `rm-rows-${(this.widgetRef()?.widgetId ?? 'w')}-${key.replace(/[^A-Za-z0-9_-]/g, '-')}`;
  }

  mixWords(g: RoadmapGroup): string {
    return `${g.green} green, ${g.amber} amber, ${g.red} red`;
  }

  tone(r: RoadmapRow): 'red' | 'amber' | 'green' | 'none' {
    const rag = r.project.rag;
    return rag === 'Red' ? 'red' : rag === 'Amber' ? 'amber' : rag === 'Green' ? 'green' : 'none';
  }

  /** The project target with the project, else the project page (F-8). */
  openProject(r: RoadmapRow): void {
    this.open({ kind: 'dashboard', target: 'project', projectId: r.project.id, departmentId: r.project.departmentKey ?? undefined });
  }

  private words(r: RoadmapRow, d: RoadmapGanttData): string {
    const day = (iso: string | null | undefined) => { const x = toDay(iso); return x ? shortDayLabel(x) : ''; };
    const p = r.project;
    const parts = [
      `${p.code} ${p.name}: ${p.rag || 'no RAG'}, ${p.statusLabel}, ${p.typeLabel}`,
      `planned ${day(r.plannedStartDate)} to ${day(r.plannedEndDate)}`,
      `Actions done ${p.actionsDone}%`,
    ];
    if (d.showBaseline) {
      parts.push(r.hasBaseline ? `baseline ${day(r.baselineStartDate)} to ${day(r.baselineEndDate)}` : 'no baseline');
      const variance = varianceWords(p.varianceWorkingDays);
      if (variance) parts.push(variance.toLowerCase());
    }
    for (const m of r.milestones) parts.push(`${markKind(m).toLowerCase()} ${m.code} ${m.name} due ${day(m.plannedDueDate)}`);
    if (d.showDependencies) {
      for (const dep of d.dependencies ?? []) {
        if (dep.predecessor.projectId === p.id || dep.successor.projectId === p.id) parts.push(dependencyWords(p.id, dep));
      }
    }
    return parts.join('; ') + '.';
  }

  /** The vertical middle of each drawn row's track, relative to the chart body. */
  private measure(): void {
    const body = this.bodyRef()?.nativeElement;
    if (!body || !(this.data()?.dependencies?.length)) return;
    const top = body.getBoundingClientRect().top;
    const next = new Map<string, number>();
    body.querySelectorAll<HTMLElement>('[data-rm-row]').forEach(el => {
      const r = el.getBoundingClientRect();
      next.set(el.dataset['rmRow'] ?? '', Math.round((r.top - top + r.height / 2) * 10) / 10);
    });
    const cur = this.centres();
    if (cur.size === next.size && [...next].every(([k, v]) => cur.get(k) === v)) return;
    this.centres.set(next);
  }
}
