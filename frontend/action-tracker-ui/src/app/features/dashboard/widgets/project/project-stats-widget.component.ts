import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { formatDate } from '@angular/common';
import { Router } from '@angular/router';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { ProjectStatsTile, ProjectStatsWidgetData } from '../../../../models/project-widget.model';
import { DashStatComponent } from '../../shared/dash-stat.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { settingChoices } from '../widget-catalog';
import { PortfolioMessageComponent, plural } from '../portfolio/portfolio-parts';
import {
  daysAgo, projectActionsDrill, projectMilestonesDrill, projectSentence, projectShown, workingDaysWords,
} from './project-parts';

/**
 * `project.stats` (WO-2026-12 W-3) — the project's tiles, chosen and ordered in the `tiles` setting: "Actions done vs
 * plan" (Actions done against the planned %, AM-11), Completion (the planned window passed — its own figure, never
 * against plan), the last status update, the forecast finish (a Completed project's actual end, AM-8), milestones,
 * open actions and risks / issues. Each tile leads to the rows behind it: the milestones, the project's action items
 * through the widget's route (the list equals the figure), the project's views.
 */
@Component({
  selector: 'app-project-stats-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashStatComponent, PortfolioMessageComponent],
  template: `
    @if (data(); as d) {
      @if (!shown()) {
        <app-portfolio-message [text]="sentence()" />
      } @else {
        <div class="dash-stats dash-stats--wide">
          @for (tile of d.tiles; track tile) {
            @switch (tile) {
              @case ('doneVsPlan') {
                <app-dash-stat icon="bi bi-speedometer2" label="Actions done vs plan" [value]="pct(d.actionsDone)"
                               [detail]="doneVsPlanDetail(d)" [tone]="(d.gapPoints ?? 0) < 0 ? 'danger' : 'brand'"
                               hint="Show the project's action items" (activate)="openItems()" />
              }
              @case ('completion') {
                <app-dash-stat icon="bi bi-calendar-range" label="Completion" [value]="pct(d.completion)"
                               detail="Planned window passed, in working days"
                               hint="Open the project's timeline" (activate)="openView('gantt')" />
              }
              @case ('lastUpdate') {
                <app-dash-stat icon="bi bi-megaphone" label="Last status update"
                               [value]="d.lastStatusUpdateAt ? (ago(d.daysSinceStatusUpdate) ?? '') : 'None'"
                               [detail]="d.isStale ? 'Stale: ' + d.staleDays + ' days' : (d.lastStatusUpdateAt ? '' : 'None submitted yet')"
                               [tone]="d.isStale ? 'danger' : 'brand'"
                               hint="Open the project's status updates" (activate)="openView('updates')" />
              }
              @case ('forecast') {
                <app-dash-stat icon="bi bi-flag-fill" [label]="d.forecastIsActual ? 'Finished' : 'Forecast finish'"
                               [value]="d.forecastDate ? day(d.forecastDate) : '—'" [detail]="forecastDetail(d)"
                               [tone]="(d.forecastVarianceWorkingDays ?? 0) > 0 ? 'danger' : 'brand'"
                               hint="Show the project's milestones" (activate)="openMilestones()" />
              }
              @case ('milestones') {
                <app-dash-stat icon="bi bi-signpost-2" label="Milestones" [value]="d.milestonesDone + ' of ' + d.milestonesTotal"
                               [detail]="d.milestonesLate + ' late · ' + d.milestonesAtRisk + ' at risk'"
                               [tone]="d.milestonesLate > 0 ? 'danger' : 'brand'"
                               hint="Show the project's milestones" (activate)="openMilestones()" />
              }
              @case ('actions') {
                <app-dash-stat icon="bi bi-list-check" label="Open actions" [value]="figure(d.actionsOpen)"
                               [detail]="d.actionsOverdue + ' overdue'" [tone]="d.actionsOverdue > 0 ? 'danger' : 'brand'"
                               hint="Show the project's open action items" (activate)="openOpen()" />
              }
              @case ('risks') {
                <app-dash-stat icon="bi bi-exclamation-triangle" label="Risks / issues"
                               [value]="d.activeRisks + ' / ' + d.activeIssues" [detail]="d.highRisks + ' rated high or critical'"
                               [tone]="d.highRisks > 0 ? 'danger' : 'brand'"
                               hint="Open the project's risk register" (activate)="openView('risks')" />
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
  styles: [`.dash-stats--wide { grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); }`],
})
export class ProjectStatsWidgetComponent extends DashboardWidget<ProjectStatsWidgetData> {
  readonly key: WidgetKey = 'project.stats';
  private readonly router = inject(Router);
  readonly pct = pct;
  readonly plural = plural;
  readonly ago = daysAgo;

  readonly shown    = computed(() => projectShown(this.data()));
  readonly sentence = computed(() => projectSentence(this.data()));
  /** The tiles chosen (before the data comes: the skeletons). */
  readonly chosen = computed(() => settingChoices(this.key, this.settings(), 'tiles') as ProjectStatsTile[]);

  labelOf(tile: ProjectStatsTile): string {
    return TILES[tile]?.[0] ?? tile;
  }
  iconOf(tile: ProjectStatsTile): string {
    return TILES[tile]?.[1] ?? 'bi bi-grid';
  }

  day(iso: string): string {
    return formatDate(iso, 'MMM d, y', 'en-US', 'UTC');
  }

  /** "Plan 55% · 25 pts behind" — Actions done against the planned % (AM-11), or no baseline. */
  doneVsPlanDetail(d: ProjectStatsWidgetData): string {
    if (d.plannedPercent == null) return 'No baseline: no plan to compare';
    const gap = d.gapPoints ?? 0;
    const words = gap === 0 ? 'on plan' : `${Math.abs(gap)} pts ${gap < 0 ? 'behind' : 'ahead'}`;
    return `Plan ${pct(d.plannedPercent)} · ${words}`;
  }

  /** "+12 working days vs baseline" — or the actual end against the baseline end (AM-8). */
  forecastDetail(d: ProjectStatsWidgetData): string {
    if (!d.forecastDate) return 'No end date';
    if (!d.baselineEndDate) return 'No baseline to compare';
    const words = workingDaysWords(d.forecastVarianceWorkingDays);
    return d.forecastIsActual ? `Finished ${words ?? 'on baseline'}` : `${words ?? 'on baseline'} vs baseline`;
  }

  openItems(): void {
    const p = this.data()?.project;
    if (p) this.open(projectActionsDrill(p, 'Action items', `${p.code} · every action item; Actions done = the Done ones`));
  }
  openOpen(): void {
    const p = this.data()?.project;
    if (p) this.open(projectActionsDrill(p, 'Open actions', `${p.code} · open action items, overdue first`, { openOnly: true }));
  }
  openMilestones(): void {
    const d = this.data();
    if (d?.project) this.open(projectMilestonesDrill('Milestones', `${d.project.code} · ${d.milestonesDone} of ${d.milestonesTotal} done`, d.milestones, d.project));
  }
  /** A view of the project page (`?view=`). */
  openView(view: 'gantt' | 'updates' | 'risks'): void {
    const p = this.data()?.project;
    if (p) this.router.navigate(['/projects', p.id], { queryParams: { view } });
  }
}

/** Each tile's label and icon (also its skeleton's while the data loads). */
const TILES: Record<ProjectStatsTile, [string, string]> = {
  doneVsPlan: ['Actions done vs plan', 'bi bi-speedometer2'],
  completion: ['Completion', 'bi bi-calendar-range'],
  lastUpdate: ['Last status update', 'bi bi-megaphone'],
  forecast:   ['Forecast finish', 'bi bi-flag-fill'],
  milestones: ['Milestones', 'bi bi-signpost-2'],
  actions:    ['Open actions', 'bi bi-list-check'],
  risks:      ['Risks / issues', 'bi bi-exclamation-triangle'],
};
