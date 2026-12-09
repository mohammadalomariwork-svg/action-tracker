import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { ProjectsStatsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashStatComponent } from '../../shared/dash-stat.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { allProjectsDrill, healthDrill, projectsDrill, underWay } from '../project-groups';

/** `projects.stats` — the Projects dashboard's seven figures; each lists the projects behind it. */
@Component({
  selector: 'app-projects-stats-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashStatComponent],
  template: `
    <div class="dash-stats">
      <app-dash-stat icon="bi bi-kanban" label="Total projects" [value]="figure(data()?.total)" [loading]="loading()"
                     hint="Show all projects" (activate)="openAll()" />
      <app-dash-stat icon="bi bi-play-circle" label="Active" [value]="figure(data()?.active)" [loading]="loading()"
                     hint="Show active projects" (activate)="openActive()" />
      <app-dash-stat icon="bi bi-check2-circle" label="Completed" [value]="figure(data()?.completed)" [loading]="loading()"
                     hint="Show completed projects" (activate)="openCompleted()" />
      <app-dash-stat icon="bi bi-hand-thumbs-up" label="On track" [value]="figure(data()?.onTrack)" [loading]="loading()"
                     hint="Show projects on track" (activate)="openHealth('OnTrack')" />
      <app-dash-stat icon="bi bi-exclamation-diamond" label="At risk" [value]="figure(data()?.atRisk)" [loading]="loading()"
                     [tone]="(data()?.atRisk ?? 0) > 0 ? 'danger' : 'brand'"
                     hint="Show projects at risk" (activate)="openHealth('AtRisk')" />
      <app-dash-stat icon="bi bi-alarm" label="Delayed" [value]="figure(data()?.delayed)" [loading]="loading()"
                     [tone]="(data()?.delayed ?? 0) > 0 ? 'danger' : 'brand'"
                     hint="Show delayed projects" (activate)="openHealth('Delayed')" />
      <app-dash-stat icon="bi bi-speedometer" label="Average actions done" [value]="figure(pct(data()?.avgProgress))" [loading]="loading()"
                     hint="Show projects under way, fewest actions done first" (activate)="openUnderWay()" />
    </div>
  `,
  styleUrl: '../styles/stat-widget.scss',
})
export class ProjectsStatsWidgetComponent extends DashboardWidget<ProjectsStatsData> {
  readonly key: WidgetKey = 'projects.stats';
  readonly pct = pct;

  private readonly projects = computed(() => this.data()?.projects ?? []);

  openAll(): void       { this.open(allProjectsDrill(this.projects())); }
  openActive(): void    { this.open(projectsDrill('Active projects', this.projects().filter(p => p.status === 2))); }
  openCompleted(): void { this.open(projectsDrill('Completed projects', this.projects().filter(p => p.health === 'Completed'))); }
  openHealth(key: string): void { this.open(healthDrill(this.projects(), key)); }
  openUnderWay(): void {
    this.open(projectsDrill('Projects under way', [...underWay(this.projects())].sort((a, b) => a.progress - b.progress),
      'Active and on-hold projects, fewest actions done first'));
  }
}
