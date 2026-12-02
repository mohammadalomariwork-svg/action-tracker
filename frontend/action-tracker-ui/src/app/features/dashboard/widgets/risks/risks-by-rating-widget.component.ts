import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { RisksByRatingData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent } from '../../shared/dash-legend.component';
import { doughnutOptions } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { doughnutData, labelOf, legendOf } from '../widget-charts';
import { RISK_RATING_COLOR, riskDrillRow } from './risk-rows';

/**
 * `risks.by-rating` (WO-2026-11 D-2) — active risks (every status but Closed) of the
 * projects in scope, by rating. A segment or legend entry lists those risks; each
 * leads to its risk page. "Active", not "open": the project page's Risks tab counts
 * the status Open only.
 */
@Component({
  selector: 'app-risks-by-rating-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="Active risks" subtitle="Every status but Closed, by rating — select a rating to see its risks" icon="bi bi-shield-exclamation">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Risks could not be loaded." (retry)="retry.emit()" />
      } @else if (!data() || data()!.total === 0) {
        <p class="panel-empty">No active risks.</p>
      } @else {
        <div class="donut">
          <div class="donut__chart">
            <canvas baseChart type="doughnut" [data]="chart()" [options]="options()"
                    role="img" aria-label="Active risks by rating"></canvas>
            <div class="donut__center">
              <span class="donut__num">{{ data()!.total }}</span>
              <span class="donut__lbl">Active</span>
            </div>
          </div>
          <app-dash-legend [items]="legend()" [stacked]="true" (pick)="openRating($event)" />
        </div>
      }
    </app-dash-panel>
  `,
  styleUrl: './risks-widget.scss',
})
export class RisksByRatingWidgetComponent extends DashboardWidget<RisksByRatingData> {
  readonly key: WidgetKey = 'risks.by-rating';

  readonly legend  = computed(() => legendOf(this.data()?.byRating, RISK_RATING_COLOR));
  readonly chart   = computed(() => doughnutData(this.legend()));
  readonly options = computed(() => { this.theme(); return doughnutOptions(i => this.inZone(() => this.openRating(this.legend()[i]?.key))); });

  openRating(key: string | undefined): void {
    if (!key) return;
    const rows = (this.data()?.risks ?? []).filter(r => String(r.rating) === key);
    this.open({ kind: 'rows', title: `${labelOf(this.legend(), key)} risks`, subtitle: 'Active risks (every status but Closed), highest score first',
      rows: rows.map(riskDrillRow), emptyText: 'No active risks with this rating.' });
  }
}
