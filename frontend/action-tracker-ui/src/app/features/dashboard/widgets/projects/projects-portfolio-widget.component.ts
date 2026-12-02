import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Router } from '@angular/router';

import { PortfolioData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashStatComponent } from '../../shared/dash-stat.component';
import { DashboardWidget } from '../dashboard-widget';

/**
 * `projects.portfolio` (WO-2026-11 D-2) — the Overview's portfolio figures (data of
 * GET /api/workspaces/summary): workspaces, projects, strategic and operational
 * projects, completion and on-time delivery. Each card opens the matching page.
 */
@Component({
  selector: 'app-projects-portfolio-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashStatComponent],
  template: `
    <div class="dash-stats">
      <app-dash-stat icon="bi bi-building" label="Total workspaces" [value]="figure(totalWorkspaces())" [loading]="loading()"
                     hint="Open Workspaces" (activate)="go('/workspaces')" />
      <app-dash-stat icon="bi bi-folder2-open" label="Total projects" [value]="figure(totalProjects())" [loading]="loading()"
                     hint="Open the Projects dashboard" (activate)="go('/dashboard/projects')" />
      <app-dash-stat icon="bi bi-bullseye" label="Strategic projects" [value]="figure(strategicProjects())" [loading]="loading()"
                     hint="Open the Projects dashboard" (activate)="go('/dashboard/projects')" />
      <app-dash-stat icon="bi bi-gear" label="Operational projects" [value]="figure(operationalProjects())" [loading]="loading()"
                     hint="Open the Projects dashboard" (activate)="go('/dashboard/projects')" />
      <app-dash-stat icon="bi bi-check2-circle" label="Project completion rate" [value]="figure(completionPct() + '%')" [loading]="loading()"
                     hint="Open the Projects dashboard" (activate)="go('/dashboard/projects')" />
      <app-dash-stat icon="bi bi-clock-history" label="Project on-time delivery" [value]="figure(deliveryPct() + '%')" [loading]="loading()"
                     hint="Open the Projects dashboard" (activate)="go('/dashboard/projects')" />
    </div>
  `,
  styleUrl: '../styles/stat-widget.scss',
})
export class ProjectsPortfolioWidgetComponent extends DashboardWidget<PortfolioData> {
  readonly key: WidgetKey = 'projects.portfolio';
  private readonly router = inject(Router);

  readonly totalWorkspaces     = computed(() => this.data()?.totalWorkspaces ?? 0);
  readonly totalProjects       = computed(() => (this.data()?.strategicProjects ?? 0) + (this.data()?.operationalProjects ?? 0));
  readonly strategicProjects   = computed(() => this.data()?.strategicProjects ?? 0);
  readonly operationalProjects = computed(() => this.data()?.operationalProjects ?? 0);
  readonly completionPct       = computed(() => Math.round(this.data()?.projectCompletionRate ?? 0));
  readonly deliveryPct         = computed(() => Math.round(this.data()?.projectOnTimeDeliveryRate ?? 0));

  go(path: string): void {
    this.router.navigate([path]);
  }
}
