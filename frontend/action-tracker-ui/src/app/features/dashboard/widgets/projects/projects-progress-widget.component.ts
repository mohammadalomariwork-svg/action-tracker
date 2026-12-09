import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { ProjectRowsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent } from '../../shared/dash-legend.component';
import { barOptions } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { barData } from '../widget-charts';
import { PROGRESS_BANDS, progressLegend, projectsDrill, underWay } from '../project-groups';

/**
 * `projects.progress-bands` — active and on-hold projects by band of actions done (`progress`). WO-2026-15 PC-1:
 * the bands stay on the work measure and say so; "Completion" now names the time measure (`timeCompletion`).
 */
@Component({
  selector: 'app-projects-progress-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="Progress of projects under way" subtitle="Active and on-hold projects by share of actions done" icon="bi bi-bar-chart-steps">
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Projects could not be loaded."
                           emptyText="No projects are under way." (retry)="retry.emit()" />
      } @else {
        <div class="chart-box">
          <canvas baseChart type="bar" [data]="chart()" [options]="options()"
                  role="img" aria-label="Projects under way by share of actions done"></canvas>
        </div>
        <app-dash-legend [items]="legend()" (pick)="openProgress($event)" />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/chart-widget.scss',
})
export class ProjectsProgressWidgetComponent extends DashboardWidget<ProjectRowsData> {
  readonly key: WidgetKey = 'projects.progress-bands';

  private readonly projects = computed(() => this.data()?.projects ?? []);
  readonly legend  = computed(() => progressLegend(this.projects()));
  readonly chart   = computed(() => barData(this.legend()));
  readonly options = computed(() => { this.theme(); return barOptions(i => this.inZone(() => this.openProgress(this.legend()[i]?.key))); });

  openProgress(key: string | undefined): void {
    const band = PROGRESS_BANDS.find(b => b.key === key);
    if (!band) return;
    this.open(projectsDrill(`Actions done ${band.label}`,
      underWay(this.projects()).filter(p => p.progress >= band.min && p.progress <= band.max), 'Projects under way'));
  }
}
