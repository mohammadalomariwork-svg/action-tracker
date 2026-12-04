import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { ProjectRowsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent } from '../../shared/dash-legend.component';
import { barOptions } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { barData, labelOf } from '../widget-charts';
import { projectsDrill, statusLegend } from '../project-groups';

/** `projects.status` — projects by life-cycle status. */
@Component({
  selector: 'app-projects-status-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="By status" subtitle="Where projects are in their life cycle" icon="bi bi-diagram-3">
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Projects could not be loaded."
                           emptyText="No projects to report on yet." (retry)="retry.emit()" />
      } @else {
        <div class="chart-box chart-box--sm">
          <canvas baseChart type="bar" [data]="chart()" [options]="options()"
                  role="img" aria-label="Projects by status"></canvas>
        </div>
        <app-dash-legend [items]="legend()" (pick)="openStatus($event)" />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/chart-widget.scss',
})
export class ProjectsStatusWidgetComponent extends DashboardWidget<ProjectRowsData> {
  readonly key: WidgetKey = 'projects.status';

  private readonly projects = computed(() => this.data()?.projects ?? []);
  readonly legend  = computed(() => statusLegend(this.projects()));
  readonly chart   = computed(() => barData(this.legend()));
  readonly options = computed(() => { this.theme(); return barOptions(i => this.inZone(() => this.openStatus(this.legend()[i]?.key)), { horizontal: true }); });

  openStatus(key: string | undefined): void {
    if (!key) return;
    this.open(projectsDrill(`${labelOf(this.legend(), key)} projects`, this.projects().filter(p => String(p.status) === key)));
  }
}
