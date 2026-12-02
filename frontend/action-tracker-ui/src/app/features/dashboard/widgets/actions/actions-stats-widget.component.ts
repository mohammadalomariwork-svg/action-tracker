import { ChangeDetectionStrategy, Component } from '@angular/core';

import { ActionsStatsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashStatComponent } from '../../shared/dash-stat.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { allActions, completedActions, escalatedActions, openActions, overdueActions } from '../action-drills';

/** `actions.stats` — the Action Items dashboard's seven headline figures; each opens the items behind it. */
@Component({
  selector: 'app-actions-stats-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashStatComponent],
  template: `
    <div class="dash-stats">
      <app-dash-stat icon="bi bi-list-check" label="Total" [value]="figure(data()?.total)" [loading]="loading()"
                     hint="Show all action items" (activate)="open(all())" />
      <app-dash-stat icon="bi bi-hourglass-split" label="Open" [value]="figure(data()?.open)" [loading]="loading()"
                     hint="Show open action items" (activate)="open(openItems())" />
      <app-dash-stat icon="bi bi-check2-circle" label="Completed" [value]="figure(data()?.completed)" [loading]="loading()"
                     hint="Show completed action items" (activate)="open(completed())" />
      <app-dash-stat icon="bi bi-alarm" label="Overdue" [value]="figure(data()?.overdue)" [loading]="loading()"
                     [tone]="(data()?.overdue ?? 0) > 0 ? 'danger' : 'brand'"
                     hint="Show overdue action items" (activate)="open(overdue())" />
      <app-dash-stat icon="bi bi-exclamation-triangle" label="Escalated" [value]="figure(data()?.escalated)" [loading]="loading()"
                     [tone]="(data()?.escalated ?? 0) > 0 ? 'danger' : 'brand'"
                     hint="Show escalated action items" (activate)="open(escalated())" />
      <app-dash-stat icon="bi bi-graph-up-arrow" label="Completion rate" [value]="figure(pct(data()?.completionRate))" [loading]="loading()"
                     hint="Show completed action items" (activate)="open(completed())" />
      <app-dash-stat icon="bi bi-calendar-check" label="Completed on time" [value]="figure(pct(data()?.onTimeRate))" [loading]="loading()"
                     hint="Show completed action items" (activate)="open(completed())" />
    </div>
  `,
  styleUrl: '../styles/stat-widget.scss',
})
export class ActionsStatsWidgetComponent extends DashboardWidget<ActionsStatsData> {
  readonly key: WidgetKey = 'actions.stats';
  readonly pct = pct;
  readonly all = allActions;
  readonly openItems = openActions;
  readonly completed = completedActions;
  readonly overdue = overdueActions;
  readonly escalated = escalatedActions;
}
