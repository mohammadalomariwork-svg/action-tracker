import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { ActionsByPriorityData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent } from '../../shared/dash-legend.component';
import { PRIORITY_COLOR, barOptions } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { barData, labelOf, legendOf } from '../widget-charts';

/** `actions.by-priority` — open action items by priority. */
@Component({
  selector: 'app-actions-by-priority-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="Open by priority" subtitle="What needs attention first" icon="bi bi-flag">
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Action items could not be loaded."
                           emptyText="No open action items." (retry)="retry.emit()" />
      } @else {
        <div class="chart-box chart-box--sm">
          <canvas baseChart type="bar" [data]="chart()" [options]="options()"
                  role="img" aria-label="Open action items by priority"></canvas>
        </div>
        <app-dash-legend [items]="legend()" (pick)="openPriority($event)" />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/chart-widget.scss',
})
export class ActionsByPriorityWidgetComponent extends DashboardWidget<ActionsByPriorityData> {
  readonly key: WidgetKey = 'actions.by-priority';

  readonly legend  = computed(() => legendOf(this.data()?.byPriority, PRIORITY_COLOR));
  readonly chart   = computed(() => barData(this.legend()));
  readonly options = computed(() => { this.theme(); return barOptions(i => this.inZone(() => this.openPriority(this.legend()[i]?.key)), { horizontal: true }); });

  openPriority(key: string | undefined): void {
    if (!key) return;
    this.open({ kind: 'actions', scope: 'all', title: `${labelOf(this.legend(), key)} priority`,
      subtitle: 'Open items only', filter: { priority: +key, openOnly: true } });
  }
}
