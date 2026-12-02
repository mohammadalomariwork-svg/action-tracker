import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router } from '@angular/router';

import { ActionsSummaryData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashStatComponent } from '../../shared/dash-stat.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { allActions, completedActions, escalatedActions, overdueActions } from '../action-drills';

/**
 * `actions.summary` (WO-2026-11 D-2) — the Overview's five action figures. A failure
 * shows dashes rather than zeros.
 */
@Component({
  selector: 'app-actions-summary-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashStatComponent],
  template: `
    <div class="dash-stats">
      <app-dash-stat icon="bi bi-list-check" label="Total actions" [value]="figure(data()?.total)" [loading]="loading()"
                     hint="Show all action items" (activate)="open(all())" />
      <app-dash-stat icon="bi bi-check2-circle" label="Completion rate" [value]="figure(pct(data()?.completionRate))" [loading]="loading()"
                     hint="Show completed action items" (activate)="open(completed())" />
      <app-dash-stat icon="bi bi-calendar-check" label="On-time delivery" [value]="figure(pct(data()?.onTimeRate))" [loading]="loading()"
                     hint="Open the Action Items dashboard" (activate)="go('/dashboard/actions')" />
      <app-dash-stat icon="bi bi-exclamation-triangle" label="Escalations" [value]="figure(data()?.escalated)" [loading]="loading()"
                     [tone]="(data()?.escalated ?? 0) > 0 ? 'danger' : 'brand'"
                     hint="Show escalated action items" (activate)="open(escalated())" />
      <app-dash-stat icon="bi bi-alarm" label="Overdue" [value]="figure(data()?.overdue)" [loading]="loading()"
                     [tone]="(data()?.overdue ?? 0) > 0 ? 'danger' : 'brand'"
                     hint="Show overdue action items" (activate)="open(overdue())" />
    </div>
  `,
  styleUrl: '../styles/stat-widget.scss',
})
export class ActionsSummaryWidgetComponent extends DashboardWidget<ActionsSummaryData> {
  readonly key: WidgetKey = 'actions.summary';
  private readonly router = inject(Router);
  readonly pct = pct;
  readonly all = allActions;
  readonly completed = completedActions;
  readonly escalated = escalatedActions;
  readonly overdue = overdueActions;

  go(path: string): void {
    this.router.navigate([path]);
  }
}
