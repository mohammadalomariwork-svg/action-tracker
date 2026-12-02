import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { StrategyObjectivesData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RankedBarsComponent, RankedItem } from '../../shared/ranked-bars.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { kpiDrillRow, objectiveDrillRow } from '../drill-rows';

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
                         emptyText="No objectives in these plans yet." />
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
      rows: this.objectives().map(objectiveDrillRow), emptyText: 'No objectives yet.' });
  }

  openObjective(item: RankedItem): void {
    const objective = this.objectives().find(o => o.id === item.id);
    if (!objective) return;
    const rows = this.kpis().filter(k => k.objectiveId === objective.id).map(kpiDrillRow);
    // Lead with the objective itself so its page is one click away
    this.open({ kind: 'rows', title: objective.code, subtitle: objective.statement,
      rows: [{ ...objectiveDrillRow(objective), title: 'Open this objective', subtitle: objective.statement }, ...rows] });
  }
}
