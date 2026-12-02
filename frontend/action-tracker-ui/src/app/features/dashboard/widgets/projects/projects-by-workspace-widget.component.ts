import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { ProjectRowsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RankedBarsComponent, RankedItem } from '../../shared/ranked-bars.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { projectsDrill, workspaceHealthItems } from '../project-groups';

/** `projects.health-by-workspace` — each workspace's projects by health; `topN` rows before "Show all". */
@Component({
  selector: 'app-projects-by-workspace-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RankedBarsComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="By workspace" subtitle="Project health in each workspace" icon="bi bi-collection">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Projects could not be loaded." (retry)="retry.emit()" />
      } @else {
        <app-ranked-bars [items]="items()" [limit]="topN()" (pick)="openWorkspace($event)" emptyText="No workspaces with projects." />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/list-widget.scss',
})
export class ProjectsByWorkspaceWidgetComponent extends DashboardWidget<ProjectRowsData> {
  readonly key: WidgetKey = 'projects.health-by-workspace';

  private readonly projects = computed(() => this.data()?.projects ?? []);
  readonly topN  = computed(() => this.setting('topN'));
  readonly items = computed(() => workspaceHealthItems(this.projects()));

  openWorkspace(item: RankedItem): void {
    this.open(projectsDrill(item.label, this.projects().filter(p => p.workspaceId === item.id), `${item.total} projects in this workspace`));
  }
}
