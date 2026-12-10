import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { ChartData } from 'chart.js';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { StrategyKpiHealthData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent, LegendItem } from '../../shared/dash-legend.component';
import { HEALTH_COLOR, doughnutOptions, pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { kpiDrillRow } from '../drill-rows';
import { strategyEmptyText } from '../widget-empty';

const KPI_HEALTH_ORDER = ['OnTrack', 'AtRisk', 'OffTrack', 'NoData'];
export const KPI_HEALTH_LABEL: Record<string, string> = {
  OnTrack: 'On track (90%+)', AtRisk: 'At risk (60–89%)', OffTrack: 'Off track (under 60%)', NoData: 'No data yet',
};

/** `strategy.kpi-health` — KPIs by achievement band for the data's year, with the average in the middle. */
@Component({
  selector: 'app-strategy-kpi-health-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="KPI health" [subtitle]="'Approved actuals against targets, ' + (data()?.year ?? '')" icon="bi bi-heart-pulse">
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="KPIs could not be loaded."
                           [emptyText]="emptyText()" (retry)="retry.emit()" />
      } @else if (data(); as d) {
        <div class="donut">
          <div class="donut__chart">
            <canvas baseChart type="doughnut" [data]="chart()" [options]="options()"
                    role="img" aria-label="KPIs by health"></canvas>
            <div class="donut__center">
              <span class="donut__num">{{ pct(d.avgAchievement) }}</span>
              <span class="donut__lbl">Avg achievement</span>
            </div>
          </div>
          <app-dash-legend [items]="legend()" [stacked]="true" (pick)="openKpiHealth($event)" />
        </div>
        <p class="chart-hint"><i class="bi bi-info-circle" aria-hidden="true"></i>Only approved actuals count. A KPI with none shows as "No data yet".</p>
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/chart-widget.scss',
})
export class StrategyKpiHealthWidgetComponent extends DashboardWidget<StrategyKpiHealthData> {
  readonly key: WidgetKey = 'strategy.kpi-health';
  readonly pct = pct;

  private readonly kpis = computed(() => this.data()?.kpiRows ?? []);
  readonly emptyText = computed(() => strategyEmptyText(this.data(), 'No KPIs have been defined yet.'));

  readonly legend = computed<LegendItem[]>(() =>
    KPI_HEALTH_ORDER.map(key => ({
      key, label: KPI_HEALTH_LABEL[key], color: HEALTH_COLOR[key],
      count: this.kpis().filter(k => k.health === key).length,
    })));

  readonly chart = computed<ChartData<'doughnut'>>(() => {
    const items = this.legend();
    return {
      labels: items.map(i => i.label),
      datasets: [{ data: items.map(i => i.count), backgroundColor: items.map(i => i.color), borderWidth: 0, spacing: 2, hoverOffset: 6 }],
    };
  });

  readonly options = computed(() => {
    this.theme();
    return doughnutOptions(i => this.inZone(() => this.openKpiHealth(this.legend()[i]?.key)));
  });

  openKpiHealth(key: string | undefined): void {
    if (!key) return;
    this.open({ kind: 'rows', title: KPI_HEALTH_LABEL[key] ?? key, subtitle: `KPIs · ${this.data()?.year}`,
      rows: this.kpis().filter(k => k.health === key).map(kpiDrillRow), emptyText: 'No KPIs in this band.' });
  }
}
