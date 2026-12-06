import { ChangeDetectionStrategy, Component } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';

import { ActionItem } from '../../../../core/models/action-item.model';
import { ActionsRecentData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { actionDueNote, actionDueTone } from '../../../../shared/utils/action-due.util';
import { StatusBadgeComponent } from '../../../../shared/components/status-badge/status-badge.component';
import { PriorityBadgeComponent } from '../../../../shared/components/priority-badge/priority-badge.component';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { NewActionButtonComponent } from '../../new-action/new-action-button.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';

/**
 * `actions.recent` — the latest action items (`topN` of them, loaded by the server), each
 * row linking to its item. Its empty state offers New Action.
 */
@Component({
  selector: 'app-recent-actions-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DatePipe, StatusBadgeComponent, PriorityBadgeComponent, DashPanelComponent, WidgetStatusComponent, NewActionButtonComponent],
  template: `
    <app-dash-panel title="Recent Items" subtitle="Latest action items — select a row to open it" icon="bi bi-clock-history">
      <a panelActions routerLink="/actions" class="panel-link">View all <i class="bi bi-arrow-right" aria-hidden="true"></i></a>

      @if (loading()) {
        @for (r of skeletonRows; track $index) {
          <div class="sk-row">
            <span class="sk" style="width:12%"></span>
            <span class="sk" style="width:40%"></span>
            <span class="sk" style="width:18%"></span>
            <span class="sk" style="width:15%"></span>
            <span class="sk" style="width:15%"></span>
          </div>
        }
      }

      @if (!loading()) {
        @if (failed()) {
          <app-widget-status [failed]="true" failedText="Recent action items could not be loaded." (retry)="retry.emit()" />
        } @else if (items().length === 0) {
          <div class="empty-panel">
            <span class="empty-panel__icon"><i class="bi bi-inbox" aria-hidden="true"></i></span>
            <p>No action items yet. Create your first one!</p>
            <app-new-action-button />
          </div>
        } @else {
          <div class="mini-table-wrap">
            <table class="mini-table">
              <thead>
                <tr>
                  <th>ID</th>
                  <th>Title</th>
                  <th>Assignee</th>
                  <th>Priority</th>
                  <th>Status</th>
                  <th>Due Date</th>
                </tr>
              </thead>
              <tbody>
                @for (item of items(); track item.id) {
                  <tr class="mini-row" [routerLink]="['/actions', item.id, 'view']">
                    <td><a class="action-id" [routerLink]="['/actions', item.id, 'view']">{{ item.actionId }}</a></td>
                    <td class="td-title">
                      <a class="wa-title text-decoration-none title-ellipsis" [routerLink]="['/actions', item.id, 'view']" [title]="item.title">{{ item.title }}</a>
                    </td>
                    <td>
                      <div class="assignee-cell">
                        @if (item.assignees?.length) {
                          <span class="avatar-xs">{{ item.assignees[0].fullName.charAt(0).toUpperCase() }}</span>
                          {{ item.assignees[0].fullName }}{{ item.assignees.length > 1 ? ' +' + (item.assignees.length - 1) : '' }}
                        } @else {
                          <span class="text-muted">Unassigned</span>
                        }
                      </div>
                    </td>
                    <td><app-priority-badge [priority]="item.priority" [code]="item.priorityCode" /></td>
                    <td><app-status-badge   [status]="item.status"   [code]="item.statusCode" /></td>
                    <td>
                      <div class="due-cell" [class]="dueDateClass(item)">
                        <span class="due-date">{{ item.dueDate | date:'MMM d, y' }}</span>
                        @if (dueDateLabel(item); as label) {
                          <span class="due-badge">{{ label }}</span>
                        }
                      </div>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './recent-actions-widget.component.scss',
})
export class RecentActionsWidgetComponent extends DashboardWidget<ActionsRecentData> {
  readonly key: WidgetKey = 'actions.recent';

  readonly skeletonRows = Array.from({ length: 4 });

  items(): ActionItem[] {
    return this.data()?.items ?? [];
  }

  /** Only open items are marked — never Done, Deferred or Cancelled (shared/utils/action-due.util.ts). */
  dueDateClass(item: ActionItem): string {
    switch (actionDueTone(item)) {
      case 'late': return 'due--overdue';
      case 'soon': return 'due--warning';
      default:     return '';
    }
  }

  /** How far the planned end is; nothing for an item that is not open. */
  dueDateLabel(item: ActionItem): string {
    return actionDueNote(item, days => days === 0 ? 'Today' : days === 1 ? 'Tomorrow' : `${days}d`);
  }
}
