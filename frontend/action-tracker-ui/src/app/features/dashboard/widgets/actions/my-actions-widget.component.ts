import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ChartData } from 'chart.js';
import { BaseChartDirective, provideCharts, withDefaultRegisterables } from 'ng2-charts';

import { ActionStatus } from '../../../../core/models/action-item.model';
import { MyActionsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashLegendComponent } from '../../shared/dash-legend.component';
import { DUE_COLOR, PRIORITY_COLOR, STATUS_COLOR, barOptions, doughnutOptions, pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { barData, doughnutData, labelOf, legendOf } from '../widget-charts';

/**
 * `actions.my-actions` — the viewer's own assignments: four figures, status as a
 * doughnut, open items by priority and by due date. Every drill-down lists the
 * viewer's own items (`scope: 'mine'`).
 */
@Component({
  selector: 'app-my-actions-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, BaseChartDirective, DashPanelComponent, DashLegendComponent, WidgetStatusComponent],
  providers: [provideCharts(withDefaultRegisterables())],
  template: `
    <app-dash-panel title="My Actions" subtitle="Select any segment to see the items" icon="bi bi-pin-angle">
      <a panelActions routerLink="/actions" class="panel-link">Open My Actions <i class="bi bi-arrow-right" aria-hidden="true"></i></a>

      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Your actions could not be loaded." (retry)="retry.emit()" />
      } @else if (!data() || data()!.total === 0) {
        <div class="empty-panel">
          <span class="empty-panel__icon"><i class="bi bi-emoji-smile" aria-hidden="true"></i></span>
          <p>No actions assigned to you — great work!</p>
        </div>
      } @else {
        <div class="my-summary">
          <button type="button" class="my-pill" (click)="openMyOpen()">
            <strong>{{ data()!.open }}</strong><span>Open</span>
          </button>
          <button type="button" class="my-pill" [class.my-pill--bad]="data()!.overdue > 0" (click)="openMyOverdue()">
            <strong>{{ data()!.overdue }}</strong><span>Overdue</span>
          </button>
          <button type="button" class="my-pill" (click)="openMyDue('next7')">
            <strong>{{ data()!.dueThisWeek }}</strong><span>Due in 7 days</span>
          </button>
          <button type="button" class="my-pill" (click)="openMyStatus('4')">
            <strong>{{ pct(data()!.completionRate) }}</strong><span>Completed</span>
          </button>
        </div>

        <div class="donut">
          <div class="donut__chart">
            <canvas baseChart type="doughnut" [data]="statusChart()" [options]="statusOptions()"
                    role="img" aria-label="My action items by status"></canvas>
            <div class="donut__center">
              <span class="donut__num">{{ data()!.total }}</span>
              <span class="donut__lbl">Assigned</span>
            </div>
          </div>
          <app-dash-legend [items]="statusLegend()" [stacked]="true" (pick)="openMyStatus($event)" />
        </div>

        <div class="my-bars">
          <div>
            <h3 class="mini-title">Open by priority</h3>
            <div class="chart-box chart-box--xs">
              <canvas baseChart type="bar" [data]="priorityChart()" [options]="priorityOptions()"
                      role="img" aria-label="My open action items by priority"></canvas>
            </div>
            <app-dash-legend [items]="priorityLegend()" (pick)="openMyPriority($event)" />
          </div>
          <div>
            <h3 class="mini-title">Open by due date</h3>
            <div class="chart-box chart-box--xs">
              <canvas baseChart type="bar" [data]="dueChart()" [options]="dueOptions()"
                      role="img" aria-label="My open action items by due date"></canvas>
            </div>
            <app-dash-legend [items]="dueLegend()" (pick)="openMyDue($event)" />
          </div>
        </div>
      }
    </app-dash-panel>
  `,
  styleUrl: './my-actions-widget.component.scss',
})
export class MyActionsWidgetComponent extends DashboardWidget<MyActionsData> {
  readonly key: WidgetKey = 'actions.my-actions';
  readonly pct = pct;

  readonly statusLegend   = computed(() => legendOf(this.data()?.byStatus, STATUS_COLOR));
  readonly priorityLegend = computed(() => legendOf(this.data()?.byPriority, PRIORITY_COLOR));
  readonly dueLegend      = computed(() => legendOf(this.data()?.byDue, DUE_COLOR));

  readonly statusChart   = computed<ChartData<'doughnut'>>(() => doughnutData(this.statusLegend()));
  readonly priorityChart = computed(() => barData(this.priorityLegend(), 34));
  readonly dueChart      = computed(() => barData(this.dueLegend(), 34));

  // Rebuilt on theme change so the resolved CSS-variable colours refresh
  readonly statusOptions   = computed(() => { this.theme(); return doughnutOptions(i => this.inZone(() => this.openMyStatus(this.statusLegend()[i]?.key))); });
  readonly priorityOptions = computed(() => { this.theme(); return barOptions(i => this.inZone(() => this.openMyPriority(this.priorityLegend()[i]?.key)), { horizontal: true }); });
  readonly dueOptions      = computed(() => { this.theme(); return barOptions(i => this.inZone(() => this.openMyDue(this.dueLegend()[i]?.key)), { horizontal: true }); });

  openMyStatus(key: string | undefined): void {
    if (!key) return;
    this.open({
      kind: 'actions', scope: 'mine', title: `My actions — ${labelOf(this.statusLegend(), key)}`,
      filter: { status: +key as ActionStatus },
      fullList: { label: 'Open in My Actions', link: ['/actions'], queryParams: { status: +key } },
    });
  }

  openMyPriority(key: string | undefined): void {
    if (!key) return;
    this.open({
      kind: 'actions', scope: 'mine', title: `My open actions — ${labelOf(this.priorityLegend(), key)} priority`,
      filter: { priority: +key, openOnly: true },
      fullList: { label: 'Open in My Actions', link: ['/actions'], queryParams: { priority: +key } },
    });
  }

  openMyDue(key: string | undefined): void {
    if (!key) return;
    this.open({
      kind: 'actions', scope: 'mine', title: `My open actions — ${labelOf(this.dueLegend(), key).toLowerCase()}`,
      filter: { dueBucket: key },
      fullList: { label: 'Open My Actions', link: ['/actions'] },
    });
  }

  openMyOpen(): void {
    this.open({ kind: 'actions', scope: 'mine', title: 'My open actions', filter: { openOnly: true },
      fullList: { label: 'Open My Actions', link: ['/actions'] } });
  }

  openMyOverdue(): void {
    this.open({ kind: 'actions', scope: 'mine', title: 'My overdue actions', filter: { overdueOnly: true },
      fullList: { label: 'Open My Actions', link: ['/actions'] } });
  }
}
