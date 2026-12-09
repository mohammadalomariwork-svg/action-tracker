import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';

import { StaffMeasure, WidgetKey } from '../../../../models/dashboard-widget.model';
import {
  OfficeActionsByDepartmentData, OfficeActionsDepartmentRow, OfficeAgeBar,
} from '../../../../models/portfolio-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { pct } from '../../shared/chart-theme';
import { DashboardNavigator } from '../../dashboard-view/dashboard-navigator';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { PortfolioMessageComponent, isReady, officeActionsDrill, readyNote } from './portfolio-parts';

type Figure = 'open' | 'overdue' | 'dueThisWeek' | 'onTime';

/**
 * `office.actions-by-department` (WO-2026-12 W-1) — the action items the office created (F-5: VP holders and the office
 * staff list), by department: open, overdue, due in the next 7 days, on time over the `periodDays` setting; a total row; the
 * open ones by age. Every number and bar lists its items; "Open tracker" when the dashboard has a tracker target.
 */
@Component({
  selector: 'app-office-actions-by-department-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [NgTemplateOutlet, DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Actions assigned by the office" [subtitle]="subtitle()" icon="bi bi-send">
      @if (tracker()) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openTracker()">
          Open tracker <i class="bi bi-arrow-right" aria-hidden="true"></i>
        </button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Office actions could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table">
              <caption class="visually-hidden">Action items created by the office, by department</caption>
              <thead>
                <tr>
                  <th scope="col">Department</th>
                  <th scope="col" class="num">Open</th>
                  <th scope="col" class="num">Overdue</th>
                  <th scope="col" class="num">Due in 7 days</th>
                  <th scope="col" class="num">On time</th>
                </tr>
              </thead>
              <tbody>
                @for (r of d.departments; track r.key ?? r.name) {
                  <ng-container *ngTemplateOutlet="row; context: { $implicit: r, total: false }" />
                }
                <ng-container *ngTemplateOutlet="row; context: { $implicit: d.total, total: true }" />
              </tbody>
            </table>
          </div>

          <ng-template #row let-r let-total="total">
            <tr [class.total]="total" (click)="openRow(r, total)">
              <th scope="row">
                @if (!total && canOpenDepartment(r)) {
                  <button type="button" class="row-btn" (click)="openDepartment(r); $event.stopPropagation()">{{ r.name }}</button>
                } @else {
                  {{ r.name }}
                }
              </th>
              <td class="num"><button type="button" class="fig" [class.fig--zero]="r.open === 0"
                      [attr.aria-label]="r.open + ' open office actions, ' + r.name"
                      (click)="openFigure(r, total, 'open'); $event.stopPropagation()">{{ r.open }}</button></td>
              <td class="num"><button type="button" class="fig" [class.fig--bad]="r.overdue > 0" [class.fig--zero]="r.overdue === 0"
                      [attr.aria-label]="r.overdue + ' overdue office actions, ' + r.name"
                      (click)="openFigure(r, total, 'overdue'); $event.stopPropagation()">{{ r.overdue }}</button></td>
              <td class="num"><button type="button" class="fig" [class.fig--zero]="r.dueThisWeek === 0"
                      [attr.aria-label]="r.dueThisWeek + ' office actions due in 7 days, ' + r.name"
                      (click)="openFigure(r, total, 'dueThisWeek'); $event.stopPropagation()">{{ r.dueThisWeek }}</button></td>
              <td class="num"><button type="button" class="fig" [class.fig--zero]="r.onTimePercent == null"
                      [attr.aria-label]="onTimeWords(r) + ', ' + r.name"
                      [attr.title]="onTimeWords(r)"
                      (click)="openFigure(r, total, 'onTime'); $event.stopPropagation()">{{ pct(r.onTimePercent) }}</button></td>
            </tr>
          </ng-template>

          @if (d.showAgeing) {
            <div class="ageing">
              <h3 id="office-ageing-{{ uid }}">Open office actions by age (days since created)</h3>
              <ul class="list-unstyled m-0" [attr.aria-labelledby]="'office-ageing-' + uid">
                @for (bar of d.ageing; track bar.key; let i = $index) {
                  <li>
                    <button type="button" class="age-bar" [attr.aria-label]="bar.count + ' open office actions ' + bar.label + ' days old'"
                            (click)="openAge(bar)">
                      <span>{{ bar.label }} days</span>
                      <span class="age-bar__track" aria-hidden="true">
                        <span class="age-bar__fill" [class.age-bar__fill--old]="i === 2" [class.age-bar__fill--oldest]="i === 3"
                              [style.width.%]="share(bar)"></span>
                      </span>
                      <span class="age-bar__n">{{ bar.count }}</span>
                    </button>
                  </li>
                }
              </ul>
            </div>
          }
          @if (note(); as n) { <app-portfolio-message class="d-block mt-2" [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './portfolio-table.scss',
})
export class OfficeActionsByDepartmentWidgetComponent extends DashboardWidget<OfficeActionsByDepartmentData> {
  readonly key: WidgetKey = 'office.actions-by-department';
  private readonly navigator = inject(DashboardNavigator, { optional: true });
  readonly pct = pct;
  readonly uid = Math.random().toString(36).slice(2, 8);

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  readonly tracker = computed(() => !!this.navigator?.tracker());
  readonly subtitle = computed(() => `Created by the office · on time over the last ${this.data()?.periodDays ?? this.setting('periodDays')} days`);
  private readonly maxAge = computed(() => Math.max(1, ...(this.data()?.ageing ?? []).map(b => b.count)));

  share(bar: OfficeAgeBar): number {
    return (bar.count / this.maxAge()) * 100;
  }

  onTimeWords(r: OfficeActionsDepartmentRow): string {
    const judged = r.closedOnTime + r.closedLate;
    return judged === 0 ? 'None closed in the period' : `${r.closedOnTime} of ${judged} closed on time`;
  }

  /** A department that is a tab of the filter opens the department target, else this dashboard filtered. */
  canOpenDepartment(r: OfficeActionsDepartmentRow): boolean {
    return !!r.key && r.isTab && !!this.navigator?.departmentDrillOffered();
  }

  openDepartment(r: OfficeActionsDepartmentRow): void {
    if (r.key) this.open({ kind: 'dashboard', target: 'department', departmentId: r.key });
  }

  openRow(r: OfficeActionsDepartmentRow, total: boolean): void {
    if (!total && this.canOpenDepartment(r)) this.openDepartment(r);
    else this.openFigure(r, total, 'open');
  }

  openFigure(r: OfficeActionsDepartmentRow, total: boolean, figure: Figure): void {
    const d = this.data();
    if (!d) return;
    const where = total ? 'All departments' : r.name;
    const department = total ? null : r.key;
    const [title, subtitle, filter, measure]: [string, string, object, StaffMeasure?] =
      figure === 'open'        ? [`${where} — open office actions`, 'Created by the office, open', { openOnly: true }]
      : figure === 'overdue'   ? [`${where} — overdue office actions`, 'Created by the office, open and overdue', { overdueOnly: true }]
      : figure === 'dueThisWeek' ? [`${where} — due in 7 days`, 'Created by the office, open, due in the next 7 days', { dueBucket: 'next7' }]
      : [`${where} — closed on time`, `${this.onTimeWords(r)} · the last ${d.periodDays} days`, {}, 'onTime'];
    this.open(officeActionsDrill(d, title, subtitle, filter, department, measure));
  }

  openAge(bar: OfficeAgeBar): void {
    const d = this.data();
    if (d) this.open(officeActionsDrill(d, `Open office actions, ${bar.label} days old`, 'Created by the office, open',
      { officeAgeBucket: bar.key }));
  }

  openTracker(): void {
    this.open({ kind: 'dashboard', target: 'tracker' });
  }
}
