import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { StrategyObjectivesData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RankedBarsComponent, RankedItem } from '../../shared/ranked-bars.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { objectiveDrillRow, objectiveKpisDrill } from '../drill-rows';
import { strategyEmptyText } from '../widget-empty';

/** `strategy.objectives-ranked` — KPI health per objective with its average achievement; `topN` rows before "Show all". */
@Component({
  selector: 'app-strategy-objectives-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RankedBarsComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Objectives" subtitle="KPI health per objective, with average achievement" icon="bi bi-flag">
      <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openObjectives()">View all</button>
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Objectives could not be loaded." (retry)="retry.emit()" />
      } @else {
        <app-ranked-bars [items]="items()" [limit]="topN()" (pick)="openObjective($event)"
                         [emptyText]="emptyText()" />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/list-widget.scss',
})
export class StrategyObjectivesWidgetComponent extends DashboardWidget<StrategyObjectivesData> {
  readonly key: WidgetKey = 'strategy.objectives-ranked';

  readonly topN = computed(() => this.setting('topN'));
  private readonly objectives = computed(() => this.data()?.objectiveRows ?? []);
  private readonly kpis       = computed(() => this.data()?.kpiRows ?? []);
  readonly emptyText = computed(() => strategyEmptyText(this.data(), 'No objectives in these plans yet.'));

  readonly items = computed<RankedItem[]>(() =>
    this.objectives().map(o => ({
      id: o.id,
      label: `${o.code} · ${o.statement}`,
      sublabel: o.orgUnitName,
      total: Math.max(o.kpiCount, 1),   // keeps a bar track for objectives with no KPIs yet
      segments: [
        { value: o.kpisOnTrack,  tone: 'good',    label: 'On track' },
        { value: o.kpisAtRisk,   tone: 'warn',    label: 'At risk' },
        { value: o.kpisOffTrack, tone: 'bad',     label: 'Off track' },
        { value: o.kpisNoData,   tone: 'neutral', label: 'No data yet' },
      ],
      trailing: pct(o.avgAchievement),
    })));

  openObjectives(): void {
    this.open({ kind: 'rows', title: 'Strategic objectives', subtitle: `KPI achievement in ${this.data()?.year ?? new Date().getFullYear()}`,
      rows: this.objectives().map(o => objectiveDrillRow(o, this.kpis())), emptyText: 'No objectives yet.' });
  }

  /** The objective's KPIs; its own page is linked from the drawer's header, so the count is the KPIs alone. */
  openObjective(item: RankedItem): void {
    const objective = this.objectives().find(o => o.id === item.id);
    if (!objective) return;
    this.open(objectiveKpisDrill(objective, this.kpis()));
  }
}
