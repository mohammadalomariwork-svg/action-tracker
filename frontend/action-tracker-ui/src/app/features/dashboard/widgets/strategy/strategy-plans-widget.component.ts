import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';

import { StrategyPlanRow } from '../../../../core/models/dashboard-analytics.model';
import { StrategyPlansData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent, LegendItem } from '../../shared/dash-legend.component';
import { BRAND, TONE, pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { barWidth, planDrillRow, planTone } from '../drill-rows';
import { strategyEmptyText } from '../widget-empty';

/** Keyed by StrategicPlanStatus value. */
const PLAN_STATUS_COLOR: Record<string, string> = { '0': TONE.neutral, '1': TONE.warn, '2': TONE.good };

/** `strategy.plans` — the plans in scope with cycle, status and average achievement; the status legend lists them by status. */
@Component({
  selector: 'app-strategy-plans-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Strategic plans" subtitle="Plans in your scope (archived plans are not shown)" icon="bi bi-journal-bookmark">
      <div panelActions>
        <app-dash-legend [items]="legend()" (pick)="openPlans($event)" />
      </div>
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Plans could not be loaded."
                           [emptyText]="emptyText()" (retry)="retry.emit()" />
      } @else {
        <div class="dash-table-wrap">
          <table class="dash-table">
            <thead>
              <tr>
                <th>Plan</th>
                <th>Status</th>
                <th class="num">Cycle</th>
                <th class="num">Objectives</th>
                <th class="num">KPIs</th>
                <th>Average achievement</th>
              </tr>
            </thead>
            <tbody>
              @for (p of plans(); track p.id) {
                <tr (click)="goToPlan(p)">
                  <td>
                    <div class="cell-title">
                      <a [routerLink]="['/strategy', 'org-units', p.orgUnitId]" (click)="$event.stopPropagation()">{{ p.name }}</a>
                      <small>{{ p.orgUnitName }}</small>
                    </div>
                  </td>
                  <td><span class="chip" [class]="'chip--' + planTone(p.status)">{{ p.statusLabel }}</span></td>
                  <td class="num">{{ p.startYear }}–{{ p.endYear }}</td>
                  <td class="num">{{ p.objectiveCount }}</td>
                  <td class="num">{{ p.kpiCount }}</td>
                  <td>
                    <div class="pbar">
                      <span class="pbar__track"><span class="pbar__fill" [style.width.%]="barWidth(p.avgAchievement)"></span></span>
                      <span class="pbar__val">{{ pct(p.avgAchievement) }}</span>
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/table-widget.scss',
})
export class StrategyPlansWidgetComponent extends DashboardWidget<StrategyPlansData> {
  readonly key: WidgetKey = 'strategy.plans';
  private readonly router = inject(Router);
  readonly pct = pct;
  readonly planTone = planTone;
  readonly barWidth = barWidth;

  readonly plans = computed(() => this.data()?.planRows ?? []);
  readonly emptyText = computed(() => strategyEmptyText(this.data(), 'There are no strategic plans in your scope yet.'));

  readonly legend = computed<LegendItem[]>(() => {
    const map = new Map<string, LegendItem>();
    for (const p of this.plans()) {
      const key = String(p.status);
      const item = map.get(key) ?? { key, label: p.statusLabel, count: 0, color: PLAN_STATUS_COLOR[key] ?? BRAND.blue };
      item.count++;
      map.set(key, item);
    }
    return [...map.values()].sort((a, b) => +b.key - +a.key);
  });

  openPlans(key?: string): void {
    const rows = key == null ? this.plans() : this.plans().filter(p => String(p.status) === key);
    const label = key == null ? 'Strategic plans' : `${rows[0]?.statusLabel ?? ''} plans`;
    this.open({ kind: 'rows', title: label, rows: rows.map(planDrillRow), emptyText: 'No plans match.' });
  }

  goToPlan(p: StrategyPlanRow): void {
    this.router.navigate(['/strategy', 'org-units', p.orgUnitId]);
  }
}
