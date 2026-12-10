import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';

import { StrategyKpiRow } from '../../../../core/models/dashboard-analytics.model';
import { StrategyKpisData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { barWidth, kpiDrillRow, kpiTone } from '../drill-rows';
import { strategyEmptyText } from '../widget-empty';

/** `strategy.kpis-weakest` — KPIs, lowest achievement first; `topN` rows, "View all" lists every one. */
@Component({
  selector: 'app-strategy-kpis-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DashPanelComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="KPIs, weakest first" subtitle="Where achievement is furthest from target" icon="bi bi-graph-down-arrow">
      @if (data(); as d) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openKpis()">View all {{ d.kpiRows.length }}</button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="KPIs could not be loaded." (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (d.kpiRows.length === 0) {
          <p class="panel-empty">{{ emptyText() }}</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table">
              <thead>
                <tr>
                  <th>KPI</th>
                  <th>Achievement</th>
                  <th>Health</th>
                </tr>
              </thead>
              <tbody>
                @for (k of d.kpiRows.slice(0, topN()); track k.id) {
                  <tr (click)="goToObjective(k)">
                    <td>
                      <div class="cell-title">
                        <a [routerLink]="['/strategy', 'objectives', k.objectiveId]" (click)="$event.stopPropagation()">{{ k.name }}</a>
                        <small>{{ k.objectiveCode }} · KPI {{ k.kpiNumber }} · {{ k.orgUnitName }}</small>
                      </div>
                    </td>
                    <td>
                      <div class="pbar">
                        <span class="pbar__track"><span class="pbar__fill" [class]="'pbar__fill--' + kpiTone(k.health)" [style.width.%]="barWidth(k.achievement)"></span></span>
                        <span class="pbar__val">{{ pct(k.achievement) }}</span>
                      </div>
                    </td>
                    <td><span class="chip" [class]="'chip--' + kpiTone(k.health)">{{ k.healthLabel }}</span></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/table-widget.scss',
})
export class StrategyKpisWidgetComponent extends DashboardWidget<StrategyKpisData> {
  readonly key: WidgetKey = 'strategy.kpis-weakest';
  readonly emptyText = computed(() => strategyEmptyText(this.data(), 'No KPIs have been defined yet.'));
  private readonly router = inject(Router);
  readonly pct = pct;
  readonly kpiTone = kpiTone;
  readonly barWidth = barWidth;

  readonly topN = computed(() => this.setting('topN'));

  openKpis(): void {
    this.open({ kind: 'rows', title: 'KPIs', subtitle: `Weakest first · ${this.data()?.year ?? new Date().getFullYear()}`,
      rows: (this.data()?.kpiRows ?? []).map(kpiDrillRow), emptyText: 'No KPIs yet.' });
  }

  goToObjective(k: StrategyKpiRow): void {
    this.router.navigate(['/strategy', 'objectives', k.objectiveId]);
  }
}
