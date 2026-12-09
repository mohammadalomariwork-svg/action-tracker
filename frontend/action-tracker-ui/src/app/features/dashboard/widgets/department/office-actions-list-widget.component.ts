import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { OfficeActionListRow, OfficeActionsListData } from '../../../../models/department-view-widget.model';
import { StatusBadgeComponent } from '../../../../shared/components/status-badge/status-badge.component';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardNavigator } from '../../dashboard-view/dashboard-navigator';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { PortfolioMessageComponent, isReady, plural, readyNote } from '../portfolio/portfolio-parts';
import { officeOpenActionsDrill } from './department-view-parts';

/**
 * `office.actions-list` (WO-2026-12 W-2) — the office's most urgent open actions (F-5: created by a VP holder or listed
 * office staff of the office), `topN` of them: most days overdue first, then the earliest planned end; the action, its
 * owner (+N more), planned end and status. A row opens the item. "View all N" opens the tracker target when the dashboard
 * has one, else the list of the office's open actions — N is the "Office actions open" tile of `portfolio.stats`.
 */
@Component({
  selector: 'app-office-actions-list-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, StatusBadgeComponent, DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Office actions" [subtitle]="subtitle()" icon="bi bi-list-check">
      @if (viewAll(); as n) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openAll()"
                [attr.aria-label]="'View all ' + n + ' open office actions' + (tracker() ? ' in the tracker' : '')">View all {{ n }}</button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Office actions could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.rows.length === 0) {
          <p class="panel-empty">The office has no open action.</p>
        } @else {
          <ul class="oal">
            @for (r of d.rows; track r.id) {
              <li class="oal__row">
                <div class="oal__main">
                  <a class="oal__title" [routerLink]="['/actions', r.id, 'view']">{{ r.title }}</a>
                  <small>{{ r.actionId }}@if (r.projectName) { · {{ r.projectName }} } @else if (r.departmentName) { · {{ r.departmentName }} }</small>
                  <small>
                    <span class="visually-hidden">Owner: </span>{{ owner(r) }}
                    · <span class="visually-hidden">Planned end </span>{{ r.dueDate | date:'MMM d, y':'UTC' }}
                  </small>
                </div>
                <div class="oal__state">
                  <app-status-badge [status]="r.status" />
                  @if (r.daysOverdue > 0) { <span class="oal__late">{{ plural(r.daysOverdue, 'day') }} overdue</span> }
                </div>
              </li>
            }
          </ul>
          @if (d.total > d.rows.length) {
            <p class="panel-foot"><span>{{ d.rows.length }} of {{ d.total }} open · {{ d.overdue }} overdue</span></p>
          } @else {
            <p class="panel-foot"><span>{{ plural(d.total, 'open action') }} · {{ d.overdue }} overdue</span></p>
          }
          @if (note(); as n) { <app-portfolio-message class="d-block mt-2" [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrls: ['../portfolio/portfolio-table.scss', './department-view.scss'],
})
export class OfficeActionsListWidgetComponent extends DashboardWidget<OfficeActionsListData> {
  readonly key: WidgetKey = 'office.actions-list';
  private readonly navigator = inject(DashboardNavigator, { optional: true });
  readonly plural = plural;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  /** "View all N" — one element as the whole block, so it is projected into the panel's header. 0 = none. */
  readonly viewAll = computed(() => (this.ready() ? this.data()?.total ?? 0 : 0));
  readonly tracker = computed(() => !!this.navigator?.tracker());
  readonly subtitle = computed(() => 'Created by the office · most days overdue first');

  owner(r: OfficeActionListRow): string {
    if (!r.ownerName) return 'Unassigned';
    return r.otherOwners > 0 ? `${r.ownerName} +${r.otherOwners}` : r.ownerName;
  }

  /** The tracker target when the dashboard has one (F-8), else the office's open actions in the drawer. */
  openAll(): void {
    const d = this.data();
    if (!d) return;
    if (this.tracker()) this.open({ kind: 'dashboard', target: 'tracker' });
    else this.open(officeOpenActionsDrill(d, d.total));
  }
}
