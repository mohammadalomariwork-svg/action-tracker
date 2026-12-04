import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { ActionsByAgeData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent } from '../../shared/dash-legend.component';
import { AGE_COLOR, barOptions } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { barData, labelOf, legendOf } from '../widget-charts';

/** `actions.by-age` — open action items by days since they were created. */
@Component({
  selector: 'app-actions-by-age-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="Open by age" subtitle="How long items have been open" icon="bi bi-clock-history">
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Action items could not be loaded."
                           emptyText="No open action items." (retry)="retry.emit()" />
      } @else {
        <div class="chart-box chart-box--sm">
          <canvas baseChart type="bar" [data]="chart()" [options]="options()"
                  role="img" aria-label="Open action items by age"></canvas>
        </div>
        <app-dash-legend [items]="legend()" (pick)="openAge($event)" />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/chart-widget.scss',
})
export class ActionsByAgeWidgetComponent extends DashboardWidget<ActionsByAgeData> {
  readonly key: WidgetKey = 'actions.by-age';

  readonly legend  = computed(() => legendOf(this.data()?.byAge, AGE_COLOR));
  readonly chart   = computed(() => barData(this.legend()));
  readonly options = computed(() => { this.theme(); return barOptions(i => this.inZone(() => this.openAge(this.legend()[i]?.key))); });

  openAge(key: string | undefined): void {
    if (!key) return;
    this.open({ kind: 'actions', scope: 'all', title: `Open for ${labelOf(this.legend(), key).toLowerCase()}`,
      subtitle: 'Open items by time since they were created', filter: { ageBucket: key } });
  }
}
