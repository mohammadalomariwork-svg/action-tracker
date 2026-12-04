import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { ActionsByDueData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent } from '../../shared/dash-legend.component';
import { DUE_COLOR, barOptions } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { barData, labelOf, legendOf } from '../widget-charts';

/** `actions.by-due` — open action items by due window: overdue, next 7 days, next 30 days, later. */
@Component({
  selector: 'app-actions-by-due-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="Open by due date" subtitle="How soon the open work is due" icon="bi bi-calendar-event">
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Action items could not be loaded."
                           emptyText="No open action items." (retry)="retry.emit()" />
      } @else {
        <div class="chart-box chart-box--sm">
          <canvas baseChart type="bar" [data]="chart()" [options]="options()"
                  role="img" aria-label="Open action items by due date"></canvas>
        </div>
        <app-dash-legend [items]="legend()" (pick)="openDue($event)" />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/chart-widget.scss',
})
export class ActionsByDueWidgetComponent extends DashboardWidget<ActionsByDueData> {
  readonly key: WidgetKey = 'actions.by-due';

  readonly legend  = computed(() => legendOf(this.data()?.byDue, DUE_COLOR));
  readonly chart   = computed(() => barData(this.legend()));
  readonly options = computed(() => { this.theme(); return barOptions(i => this.inZone(() => this.openDue(this.legend()[i]?.key))); });

  openDue(key: string | undefined): void {
    if (!key) return;
    this.open({ kind: 'actions', scope: 'all', title: labelOf(this.legend(), key),
      subtitle: 'Open items by due date', filter: { dueBucket: key } });
  }
}
