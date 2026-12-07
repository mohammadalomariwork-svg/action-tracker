import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Router } from '@angular/router';

import { StrategyStatsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashStatComponent } from '../../shared/dash-stat.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { kpiDrillRow, objectiveDrillRow, planDrillRow, projectDrillRow } from '../drill-rows';

/**
 * `strategy.stats` — the Strategy dashboard's seven figures for the data's year; each
 * lists what is behind it (approvals open My Approvals).
 */
@Component({
  selector: 'app-strategy-stats-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashStatComponent],
  template: `
    <div class="dash-stats">
      <app-dash-stat icon="bi bi-journal-bookmark" label="Strategic plans" [value]="figure(data()?.plans)" [loading]="loading()"
                     hint="Show strategic plans" (activate)="openPlans()" />
      <app-dash-stat icon="bi bi-flag" label="Objectives" [value]="figure(data()?.objectives)" [loading]="loading()"
                     hint="Show strategic objectives" (activate)="openObjectives()" />
      <app-dash-stat icon="bi bi-graph-up-arrow" label="KPIs" [value]="figure(data()?.kpis)" [loading]="loading()"
                     hint="Show KPIs, weakest first" (activate)="openKpis()" />
      <app-dash-stat icon="bi bi-speedometer" label="Average achievement" [value]="figure(pct(data()?.avgAchievement))" [loading]="loading()"
                     hint="Show KPIs with approved actuals" (activate)="openKpisWithData()" />
      <app-dash-stat icon="bi bi-clipboard-data" label="KPIs reporting" [loading]="loading()"
                     [value]="figure((data()?.kpisWithData ?? 0) + '/' + (data()?.kpis ?? 0))"
                     hint="Show KPIs with approved actuals" (activate)="openKpisWithData()" />
      <app-dash-stat icon="bi bi-kanban" label="Strategic projects" [loading]="loading()"
                     [value]="figure(data()?.strategicProjects)"
                     hint="Show strategic projects" (activate)="openProjects()" />
      <app-dash-stat icon="bi bi-hourglass-split" label="Actuals awaiting approval" [loading]="loading()"
                     [value]="figure(data()?.actualsPendingApproval)"
                     hint="Go to My Approvals" (activate)="goToApprovals()" />
    </div>
  `,
  styleUrl: '../styles/stat-widget.scss',
})
export class StrategyStatsWidgetComponent extends DashboardWidget<StrategyStatsData> {
  readonly key: WidgetKey = 'strategy.stats';
  private readonly router = inject(Router);
  readonly pct = pct;

  /** The year the rows measure (before the first load: this year, the default the server uses). */
  private readonly year = computed(() => this.data()?.year ?? new Date().getFullYear());
  private readonly kpis = computed(() => this.data()?.kpiRows ?? []);

  openPlans(): void {
    this.open({ kind: 'rows', title: 'Strategic plans', rows: (this.data()?.planRows ?? []).map(planDrillRow), emptyText: 'No plans match.' });
  }

  openObjectives(): void {
    this.open({ kind: 'rows', title: 'Strategic objectives', subtitle: `KPI achievement in ${this.year()}`,
      rows: (this.data()?.objectiveRows ?? []).map(o => objectiveDrillRow(o, this.data()?.kpiRows ?? [])), emptyText: 'No objectives yet.' });
  }

  openKpis(): void {
    this.open({ kind: 'rows', title: 'KPIs', subtitle: `Weakest first · ${this.year()}`,
      rows: this.kpis().map(kpiDrillRow), emptyText: 'No KPIs yet.' });
  }

  openKpisWithData(): void {
    this.open({ kind: 'rows', title: 'KPIs with approved actuals', subtitle: `Weakest first · ${this.year()}`,
      rows: this.kpis().filter(k => k.achievement != null).map(kpiDrillRow),
      emptyText: 'No KPI has approved actuals for this year yet.' });
  }

  openProjects(): void {
    this.open({ kind: 'rows', title: 'Strategic projects', subtitle: 'Linked to the objectives in scope',
      rows: (this.data()?.projectRows ?? []).map(projectDrillRow), emptyText: 'No strategic projects are linked yet.' });
  }

  goToApprovals(): void {
    this.router.navigate(['/approvals']);
  }
}
