import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { ChartData } from 'chart.js';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { ActionsTrendData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { BRAND, TONE, lineOptions } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';

/** `actions.created-vs-completed` — items created and completed per week; `weeks` sets the length. */
@Component({
  selector: 'app-actions-trend-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="Created vs completed" [subtitle]="'Last ' + weeks() + ' weeks'" icon="bi bi-graph-up">
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="The trend could not be loaded."
                           emptyText="No action items were created or completed in these weeks." (retry)="retry.emit()" />
      } @else {
        <div class="chart-box">
          <canvas baseChart type="line" [data]="chart()" [options]="options()"
                  role="img" aria-label="Action items created and completed per week"></canvas>
        </div>
        <p class="chart-hint"><i class="bi bi-info-circle" aria-hidden="true"></i>Completed above created means the backlog is shrinking.</p>
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/chart-widget.scss',
})
export class ActionsTrendWidgetComponent extends DashboardWidget<ActionsTrendData> {
  readonly key: WidgetKey = 'actions.created-vs-completed';

  readonly weeks = computed(() => this.setting('weeks'));

  readonly chart = computed<ChartData<'line'>>(() => {
    const trend = this.data()?.trend ?? [];
    return {
      labels: trend.map(t => t.label),
      datasets: [
        { label: 'Created', data: trend.map(t => t.created), borderColor: BRAND.blue, backgroundColor: 'rgba(77,139,255,0.14)',
          fill: true, tension: 0.35, pointRadius: 3, pointBackgroundColor: BRAND.blue },
        { label: 'Completed', data: trend.map(t => t.completed), borderColor: TONE.good, backgroundColor: 'rgba(16,185,129,0.10)',
          fill: true, tension: 0.35, pointRadius: 3, pointBackgroundColor: TONE.good },
      ],
    };
  });

  readonly options = computed(() => { this.theme(); return lineOptions(); });
}
