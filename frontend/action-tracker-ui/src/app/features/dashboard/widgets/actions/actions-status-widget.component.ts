import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { ActionStatus } from '../../../../core/models/action-item.model';
import { ActionsStatusData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent } from '../../shared/dash-legend.component';
import { STATUS_COLOR, doughnutOptions } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { doughnutData, labelOf, legendOf } from '../widget-charts';

/** `actions.status` — every action item by status; a segment or legend entry opens its items. */
@Component({
  selector: 'app-actions-status-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="By status" subtitle="Every action item" icon="bi bi-pie-chart">
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Action items could not be loaded."
                           emptyText="No action items to report on yet." (retry)="retry.emit()" />
      } @else if (data(); as d) {
        <div class="donut">
          <div class="donut__chart">
            <canvas baseChart type="doughnut" [data]="chart()" [options]="options()"
                    role="img" aria-label="Action items by status"></canvas>
            <div class="donut__center">
              <span class="donut__num">{{ d.total }}</span>
              <span class="donut__lbl">Items</span>
            </div>
          </div>
          <app-dash-legend [items]="legend()" [stacked]="true" (pick)="openStatus($event)" />
        </div>
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/chart-widget.scss',
})
export class ActionsStatusWidgetComponent extends DashboardWidget<ActionsStatusData> {
  readonly key: WidgetKey = 'actions.status';

  readonly legend  = computed(() => legendOf(this.data()?.byStatus, STATUS_COLOR));
  readonly chart   = computed(() => doughnutData(this.legend()));
  // Rebuilt on theme change so the resolved CSS-variable colours refresh
  readonly options = computed(() => { this.theme(); return doughnutOptions(i => this.inZone(() => this.openStatus(this.legend()[i]?.key))); });

  openStatus(key: string | undefined): void {
    if (!key) return;
    this.open({ kind: 'actions', scope: 'all', title: `${labelOf(this.legend(), key)} action items`,
      filter: { status: +key as ActionStatus } });
  }
}
