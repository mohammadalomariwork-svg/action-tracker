import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';

import { DashboardAnalyticsService } from '../../../core/services/dashboard-analytics.service';
import { ProjectsDashboard } from '../../../core/models/dashboard-analytics.model';
import { WidgetState } from '../../../models/dashboard-widget.model';

import { BreadcrumbComponent } from '../../../shared/components/breadcrumb/breadcrumb.component';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
import { DashTabsComponent } from '../shared/dash-tabs.component';
import { DrilldownPanelComponent } from '../shared/drilldown-panel.component';
import { DrilldownRequest } from '../shared/drilldown.model';
import { ProjectsStatsWidgetComponent } from '../widgets/projects/projects-stats-widget.component';
import { ProjectsHealthWidgetComponent } from '../widgets/projects/projects-health-widget.component';
import { ProjectsStatusWidgetComponent } from '../widgets/projects/projects-status-widget.component';
import { ProjectsTypeSplitWidgetComponent } from '../widgets/projects/projects-type-split-widget.component';
import { ProjectsProgressWidgetComponent } from '../widgets/projects/projects-progress-widget.component';
import { ProjectsByWorkspaceWidgetComponent } from '../widgets/projects/projects-by-workspace-widget.component';
import { ProjectsAttentionWidgetComponent } from '../widgets/projects/projects-attention-widget.component';
import { ProjectsMilestonesWidgetComponent } from '../widgets/projects/projects-milestones-widget.component';

/**
 * Project portfolio: how many projects are on track, at risk or late, how far
 * along they are, and which milestones are slipping. Charts are grouped from
 * the project rows the API returns, so a drill-down lists exactly what a
 * segment counted.
 *
 * Built from widgets (WO-2026-11 D-2): projects.stats, .health, .status, .type-split,
 * .progress-bands, .health-by-workspace, .attention and .milestones, all drawn from the
 * one /api/dashboard/projects response.
 */
@Component({
  selector: 'app-projects-dashboard',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    BreadcrumbComponent, PageHeaderComponent, DashTabsComponent, DrilldownPanelComponent,
    ProjectsStatsWidgetComponent, ProjectsHealthWidgetComponent, ProjectsStatusWidgetComponent,
    ProjectsTypeSplitWidgetComponent, ProjectsProgressWidgetComponent, ProjectsByWorkspaceWidgetComponent,
    ProjectsAttentionWidgetComponent, ProjectsMilestonesWidgetComponent,
  ],
  templateUrl: './projects-dashboard.component.html',
  styleUrl: './projects-dashboard.component.scss',
})
export class ProjectsDashboardComponent implements OnInit {
  private readonly analytics = inject(DashboardAnalyticsService);

  readonly data    = signal<ProjectsDashboard | null>(null);
  readonly loading = signal(true);
  readonly failed  = signal(false);
  readonly drill   = signal<DrilldownRequest | null>(null);

  /** What every widget on the page is drawn from. */
  readonly state = computed<WidgetState<ProjectsDashboard>>(() =>
    ({ data: this.data(), loading: this.loading(), failed: this.failed() }));

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.analytics.getProjects().subscribe({
      next: d => { this.data.set(d); this.loading.set(false); },
      error: () => { this.loading.set(false); this.failed.set(true); },
    });
  }
}
