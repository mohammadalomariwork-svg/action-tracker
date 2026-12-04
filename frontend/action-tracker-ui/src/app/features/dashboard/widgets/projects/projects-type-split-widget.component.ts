import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { ProjectRowsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent } from '../../shared/dash-legend.component';
import { doughnutOptions } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { doughnutData, labelOf } from '../widget-charts';
import { projectsDrill, typeLegend } from '../project-groups';

/** `projects.type-split` — strategic vs operational projects (the global classification). */
@Component({
  selector: 'app-projects-type-split-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="Strategic vs operational" subtitle="Portfolio mix" icon="bi bi-bullseye">
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Projects could not be loaded."
                           emptyText="No projects to report on yet." (retry)="retry.emit()" />
      } @else {
        <div class="donut">
          <div class="donut__chart">
            <canvas baseChart type="doughnut" [data]="chart()" [options]="options()"
                    role="img" aria-label="Projects by type"></canvas>
          </div>
          <app-dash-legend [items]="legend()" [stacked]="true" (pick)="openType($event)" />
        </div>
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/chart-widget.scss',
})
export class ProjectsTypeSplitWidgetComponent extends DashboardWidget<ProjectRowsData> {
  readonly key: WidgetKey = 'projects.type-split';

  private readonly projects = computed(() => this.data()?.projects ?? []);
  readonly legend  = computed(() => typeLegend(this.projects()));
  readonly chart   = computed(() => doughnutData(this.legend()));
  readonly options = computed(() => { this.theme(); return doughnutOptions(i => this.inZone(() => this.openType(this.legend()[i]?.key))); });

  openType(key: string | undefined): void {
    if (!key) return;
    this.open(projectsDrill(`${labelOf(this.legend(), key)} projects`, this.projects().filter(p => String(p.projectType) === key)));
  }
}
