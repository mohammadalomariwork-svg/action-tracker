import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';

import { DashboardAnalyticsService } from '../../../core/services/dashboard-analytics.service';
import { ActionItemsDashboard } from '../../../core/models/dashboard-analytics.model';
import { WidgetState } from '../../../models/dashboard-widget.model';

import { BreadcrumbComponent } from '../../../shared/components/breadcrumb/breadcrumb.component';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
import { DashTabsComponent } from '../shared/dash-tabs.component';
import { DrilldownPanelComponent } from '../shared/drilldown-panel.component';
import { DrilldownRequest } from '../shared/drilldown.model';
import { ActionsStatsWidgetComponent } from '../widgets/actions/actions-stats-widget.component';
import { ActionsStatusWidgetComponent } from '../widgets/actions/actions-status-widget.component';
import { ActionsTrendWidgetComponent } from '../widgets/actions/actions-trend-widget.component';
import { ActionsByPriorityWidgetComponent } from '../widgets/actions/actions-by-priority-widget.component';
import { ActionsByDueWidgetComponent } from '../widgets/actions/actions-by-due-widget.component';
import { ActionsByAgeWidgetComponent } from '../widgets/actions/actions-by-age-widget.component';
import { ActionsByWorkspaceWidgetComponent } from '../widgets/actions/actions-by-workspace-widget.component';
import { TeamWorkloadWidgetComponent } from '../widgets/staff/team-workload-widget.component';

/**
 * Action-item performance across everything the user can see: how much is
 * open, late or escalated, how it is trending, and where the load sits.
 * Every figure and chart segment opens the list of items behind it.
 *
 * Built from widgets (WO-2026-11 D-2): actions.stats, .status, .created-vs-completed,
 * .by-priority, .by-due, .by-age, staff.workload and actions.by-workspace, all drawn
 * from the one /api/dashboard/action-items response.
 */
@Component({
  selector: 'app-actions-dashboard',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    BreadcrumbComponent, PageHeaderComponent, DashTabsComponent, DrilldownPanelComponent,
    ActionsStatsWidgetComponent, ActionsStatusWidgetComponent, ActionsTrendWidgetComponent,
    ActionsByPriorityWidgetComponent, ActionsByDueWidgetComponent, ActionsByAgeWidgetComponent,
    TeamWorkloadWidgetComponent, ActionsByWorkspaceWidgetComponent,
  ],
  templateUrl: './actions-dashboard.component.html',
  styleUrl: './actions-dashboard.component.scss',
})
export class ActionsDashboardComponent implements OnInit {
  private readonly analytics = inject(DashboardAnalyticsService);

  readonly data    = signal<ActionItemsDashboard | null>(null);
  readonly loading = signal(true);
  readonly failed  = signal(false);
  readonly drill   = signal<DrilldownRequest | null>(null);

  /** What every widget on the page is drawn from. */
  readonly state = computed<WidgetState<ActionItemsDashboard>>(() =>
    ({ data: this.data(), loading: this.loading(), failed: this.failed() }));

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.analytics.getActionItems().subscribe({
      next: d => { this.data.set(d); this.loading.set(false); },
      error: () => { this.loading.set(false); this.failed.set(true); },
    });
  }
}
