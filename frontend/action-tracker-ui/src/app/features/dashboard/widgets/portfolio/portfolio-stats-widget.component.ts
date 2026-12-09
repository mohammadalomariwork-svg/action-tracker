import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { PortfolioStatsData, PortfolioTile } from '../../../../models/portfolio-widget.model';
import { DashStatComponent } from '../../shared/dash-stat.component';
import { RagMixComponent } from '../../shared/rag.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { settingChoices } from '../widget-catalog';
import {
  PortfolioMessageComponent, isReady, milestonesBehind, officeActionsDrill, plural, projectsBehind, projectsWithCount,
  readyNote,
} from './portfolio-parts';

/**
 * `portfolio.stats` (WO-2026-12 W-1) — the portfolio's tiles, chosen and ordered in the `tiles` setting. Counts over the
 * office's projects with a RAG; "Actions done vs plan" compares Actions done with the planned % (AM-11). Each tile lists
 * the rows behind it.
 */
@Component({
  selector: 'app-portfolio-stats-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashStatComponent, RagMixComponent, PortfolioMessageComponent],
  template: `
    @if (data(); as d) {
      @if (!ready()) {
        <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
      } @else {
        @if (note(); as n) { <app-portfolio-message class="pf-note" [text]="n" [note]="true" /> }
        <div class="dash-stats dash-stats--wide">
          @for (tile of d.tiles; track tile) {
            @switch (tile) {
              @case ('active') {
                <app-dash-stat icon="bi bi-kanban" label="Active projects" [value]="figure(d.activeProjects)"
                               [detail]="d.strategic + ' strategic · ' + d.operational + ' operational'"
                               hint="Show the projects with a RAG" (activate)="openActive()" />
              }
              @case ('health') {
                <app-dash-stat icon="bi bi-heart-pulse" label="Health" value=""
                               [tone]="d.red > 0 ? 'danger' : 'brand'"
                               hint="Show the projects, red first" (activate)="openActive()">
                  <app-rag-mix [green]="d.green" [amber]="d.amber" [red]="d.red" [stacked]="true" />
                </app-dash-stat>
              }
              @case ('milestonesOnTime') {
                <app-dash-stat icon="bi bi-flag" label="Milestones on time" [value]="pct(d.milestonesOnTimePercent)"
                               [detail]="d.milestonesOnTimeInPeriod + ' of ' + d.milestonesDueInPeriod + ' due this period'"
                               hint="Show the milestones due this period" (activate)="openDueInPeriod()" />
              }
              @case ('behind') {
                <app-dash-stat icon="bi bi-hourglass-split" label="Behind schedule" [value]="figure(d.behindSchedule)"
                               [tone]="d.behindSchedule > 0 ? 'danger' : 'brand'"
                               [detail]="d.withoutBaseline > 0 ? plural(d.withoutBaseline, 'project') + ' without a baseline' : ''"
                               hint="Show the projects behind schedule" (activate)="openBehind()" />
              }
              @case ('doneVsPlan') {
                <app-dash-stat icon="bi bi-speedometer2" label="Actions done vs plan" [value]="pct(d.actionsDone)"
                               [detail]="doneVsPlanDetail(d)"
                               [tone]="(d.gapPoints ?? 0) < 0 ? 'danger' : 'brand'"
                               hint="Show the projects with a baseline" (activate)="openCompared()" />
              }
              @case ('milestonesNext30') {
                <app-dash-stat icon="bi bi-calendar-event" label="Milestones next 30 days" [value]="figure(d.milestonesNext30)"
                               [detail]="d.milestonesOverdue + ' overdue'"
                               [tone]="d.milestonesOverdue > 0 ? 'danger' : 'brand'"
                               hint="Show the milestones due in the next 30 days" (activate)="openNext30()" />
              }
              @case ('officeActions') {
                <app-dash-stat icon="bi bi-send" label="Office actions open" [value]="figure(d.officeActionsOpen)"
                               [detail]="d.officeActionsOverdue + ' overdue · ' + d.officeActionsDueThisWeek + ' due in 7 days'"
                               [tone]="d.officeActionsOverdue > 0 ? 'danger' : 'brand'"
                               hint="Show the office's open action items" (activate)="openOfficeActions()" />
              }
              @case ('decisions') {
                <app-dash-stat icon="bi bi-signpost-split" label="Decisions pending" [value]="figure(d.decisionsPending)"
                               [detail]="d.decisionsOld + ' older than ' + d.decisionOldAfterDays + ' days'"
                               hint="Show the projects waiting for a decision" (activate)="openDecisions()" />
              }
              @case ('highRisks') {
                <app-dash-stat icon="bi bi-exclamation-triangle" label="Active high risks" [value]="figure(d.highRisks)"
                               [tone]="d.highRisks > 0 ? 'danger' : 'brand'"
                               detail="High and critical risks and issues"
                               hint="Show the projects with high risks" (activate)="openHighRisks()" />
              }
            }
          }
        </div>
      }
    } @else {
      <div class="dash-stats dash-stats--wide">
        @for (tile of chosen(); track tile) {
          <app-dash-stat [icon]="iconOf(tile)" [label]="labelOf(tile)" [value]="figure(null)" [loading]="loading()" />
        }
      </div>
    }
  `,
  styleUrl: '../styles/stat-widget.scss',
  // Nine tiles with a detail line each: wider than the other stat rows' 150 px, so a label keeps its words whole.
  styles: [`.pf-note { margin-bottom: 10px; } .dash-stats--wide { grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); }`],
})
export class PortfolioStatsWidgetComponent extends DashboardWidget<PortfolioStatsData> {
  readonly key: WidgetKey = 'portfolio.stats';
  readonly pct = pct;
  readonly plural = plural;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  /** The tiles chosen (before the data comes: the skeletons). */
  readonly chosen = computed(() => settingChoices(this.key, this.settings(), 'tiles') as PortfolioTile[]);

  private readonly projects   = computed(() => this.data()?.projects ?? []);
  private readonly milestones = computed(() => this.data()?.milestones ?? []);

  labelOf(tile: PortfolioTile): string {
    return TILES[tile]?.[0] ?? tile;
  }
  iconOf(tile: PortfolioTile): string {
    return TILES[tile]?.[1] ?? 'bi bi-grid';
  }

  doneVsPlanDetail(d: PortfolioStatsData): string {
    if (d.compared === 0) return 'No project with a baseline';
    const gap = d.gapPoints ?? 0;
    const words = gap === 0 ? 'on plan' : `${Math.abs(gap)} pts ${gap < 0 ? 'behind' : 'ahead'}`;
    return `Plan ${pct(d.plan)} · ${words} · ${plural(d.compared, 'project')}`;
  }

  openActive(): void {
    this.open(projectsBehind('Active projects', 'Active and on-hold projects with a RAG, red first', this.projects()));
  }
  openBehind(): void {
    this.open(projectsBehind('Behind schedule', 'Projects whose forecast finish is past their baseline',
      this.projects().filter(p => p.isBehindSchedule)));
  }
  openCompared(): void {
    this.open(projectsBehind('Actions done vs plan', 'Projects with a baseline: Actions done against the planned %',
      this.projects().filter(p => p.plannedPercent != null)));
  }
  openDueInPeriod(): void {
    this.open(milestonesBehind('Milestones due this period', 'Baseline due date in the period; on time or not',
      this.milestones().filter(m => m.dueInPeriod)));
  }
  openNext30(): void {
    this.open(milestonesBehind('Milestones next 30 days', 'Not done, planned due in the next 30 days',
      this.milestones().filter(m => m.next30)));
  }
  openOfficeActions(): void {
    const d = this.data();
    if (d) this.open(officeActionsDrill(d, 'Office actions open', 'Created by the office, open', { openOnly: true }));
  }
  openDecisions(): void {
    this.open(projectsWithCount('Decisions pending', 'Projects waiting for a decision', this.projects(),
      p => p.decisionsPending, n => plural(n, 'decision'), 'decisions'));
  }
  openHighRisks(): void {
    this.open(projectsWithCount('Active high risks', 'High and critical risks and issues', this.projects(),
      p => p.highRisks, n => plural(n, 'high risk'), 'risks'));
  }
}

/** Each tile's label and icon (also its skeleton's while the data loads). */
const TILES: Record<PortfolioTile, [string, string]> = {
  active:           ['Active projects', 'bi bi-kanban'],
  health:           ['Health', 'bi bi-heart-pulse'],
  milestonesOnTime: ['Milestones on time', 'bi bi-flag'],
  behind:           ['Behind schedule', 'bi bi-hourglass-split'],
  doneVsPlan:       ['Actions done vs plan', 'bi bi-speedometer2'],
  milestonesNext30: ['Milestones next 30 days', 'bi bi-calendar-event'],
  officeActions:    ['Office actions open', 'bi bi-send'],
  decisions:        ['Decisions pending', 'bi bi-signpost-split'],
  highRisks:        ['Active high risks', 'bi bi-exclamation-triangle'],
};
