import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { ProjectRowsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent } from '../../shared/dash-legend.component';
import { doughnutOptions } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { doughnutData } from '../widget-charts';
import { healthDrill, healthLegend } from '../project-groups';

/** `projects.health` — projects by health (grouped from the rows, so a segment's list is what it counted). */
@Component({
  selector: 'app-projects-health-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="Health" subtitle="Is each project where it should be?" icon="bi bi-heart-pulse">
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Projects could not be loaded."
                           emptyText="No projects to report on yet." (retry)="retry.emit()" />
      } @else if (data(); as d) {
        <div class="donut">
          <div class="donut__chart">
            <canvas baseChart type="doughnut" [data]="chart()" [options]="options()"
                    role="img" aria-label="Projects by health"></canvas>
            <div class="donut__center">
              <span class="donut__num">{{ d.total }}</span>
              <span class="donut__lbl">Projects</span>
            </div>
          </div>
          <app-dash-legend [items]="legend()" [stacked]="true" (pick)="openHealth($event)" />
        </div>
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/chart-widget.scss',
})
export class ProjectsHealthWidgetComponent extends DashboardWidget<ProjectRowsData> {
  readonly key: WidgetKey = 'projects.health';

  private readonly projects = computed(() => this.data()?.projects ?? []);
  readonly legend  = computed(() => healthLegend(this.projects()));
  readonly chart   = computed(() => doughnutData(this.legend()));
  readonly options = computed(() => { this.theme(); return doughnutOptions(i => this.inZone(() => this.openHealth(this.legend()[i]?.key))); });

  openHealth(key: string | undefined): void {
    if (!key) return;
    this.open(healthDrill(this.projects(), key));
  }
}
