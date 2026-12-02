import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { DashboardAnalyticsService } from '../../../core/services/dashboard-analytics.service';
import { StrategyDashboard } from '../../../core/models/dashboard-analytics.model';
import { WidgetState } from '../../../models/dashboard-widget.model';

import { BreadcrumbComponent } from '../../../shared/components/breadcrumb/breadcrumb.component';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
import { DashTabsComponent } from '../shared/dash-tabs.component';
import { DrilldownPanelComponent } from '../shared/drilldown-panel.component';
import { DrilldownRequest } from '../shared/drilldown.model';
import { StrategyStatsWidgetComponent } from '../widgets/strategy/strategy-stats-widget.component';
import { StrategyKpiHealthWidgetComponent } from '../widgets/strategy/strategy-kpi-health-widget.component';
import { StrategyObjectivesWidgetComponent } from '../widgets/strategy/strategy-objectives-widget.component';
import { StrategyKpisWidgetComponent } from '../widgets/strategy/strategy-kpis-widget.component';
import { StrategyProjectsWidgetComponent } from '../widgets/strategy/strategy-projects-widget.component';
import { StrategyPlansWidgetComponent } from '../widgets/strategy/strategy-plans-widget.component';

/**
 * Strategy execution for a chosen year: how KPIs are performing against their
 * targets, rolled up to objectives and plans, alongside the strategic
 * projects that deliver them.
 *
 * Built from widgets (WO-2026-11 D-2): strategy.stats, .kpi-health, .objectives-ranked,
 * .kpis-weakest, .projects and .plans, all drawn from the one /api/dashboard/strategy
 * response for the chosen year.
 */
@Component({
  selector: 'app-strategy-dashboard',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule, RouterLink, BreadcrumbComponent, PageHeaderComponent, DashTabsComponent, DrilldownPanelComponent,
    StrategyStatsWidgetComponent, StrategyKpiHealthWidgetComponent, StrategyObjectivesWidgetComponent,
    StrategyKpisWidgetComponent, StrategyProjectsWidgetComponent, StrategyPlansWidgetComponent,
  ],
  templateUrl: './strategy-dashboard.component.html',
  styleUrl: './strategy-dashboard.component.scss',
})
export class StrategyDashboardComponent implements OnInit {
  private readonly analytics = inject(DashboardAnalyticsService);

  private readonly thisYear = new Date().getFullYear();
  readonly years = [this.thisYear - 2, this.thisYear - 1, this.thisYear, this.thisYear + 1];
  readonly year  = signal(this.thisYear);

  readonly data    = signal<StrategyDashboard | null>(null);
  readonly loading = signal(true);
  readonly failed  = signal(false);
  readonly drill   = signal<DrilldownRequest | null>(null);

  /** What every widget on the page is drawn from. */
  readonly state = computed<WidgetState<StrategyDashboard>>(() =>
    ({ data: this.data(), loading: this.loading(), failed: this.failed() }));

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.analytics.getStrategy(this.year()).subscribe({
      next: d => { this.data.set(d); this.loading.set(false); },
      error: () => { this.loading.set(false); this.failed.set(true); },
    });
  }

  onYearChange(value: number | string): void {
    this.year.set(+value);
    this.load();
  }
}
