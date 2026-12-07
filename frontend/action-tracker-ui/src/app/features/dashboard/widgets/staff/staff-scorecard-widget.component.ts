import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';

import { StaffMeasure, StaffMember, StaffPerformanceData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { ActionDrill } from '../../shared/drilldown.model';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { StaffPeriodNoteComponent } from './staff-period-note.component';
import { measureDrill, openDrill, overdueDrill, personDrill } from './staff-drills';

/** A count column: the person's figure and the list it opens. */
interface CountColumn {
  head: string;
  /** What the figure counts, for the button's name: "3 completed on time by Alice". */
  noun: string;
  value: (p: StaffMember) => number;
  drill: (p: StaffMember, d: StaffPerformanceData) => ActionDrill;
  tone?: 'good' | 'bad';
}

const measure = (m: StaffMeasure) => (p: StaffMember, d: StaffPerformanceData) => measureDrill(m, d, p);

/**
 * `staff.scorecard` (WO-2026-11 D-5) — every person with a figure, most overdue first (the server's
 * order); `topN` rows before "Show all". Each count opens its items by status; a name opens all of the
 * person's figures.
 */
@Component({
  selector: 'app-staff-scorecard-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, WidgetStatusComponent, StaffPeriodNoteComponent],
  template: `
    <app-dash-panel title="Person scorecard" subtitle="Assigned, completed, on time, overdue and open per person" icon="bi bi-person-lines-fill">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="The scorecard could not be loaded." (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (d.people.length === 0) {
          <p class="panel-empty">No one has action items in this period or open now.</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table sc-table">
              <thead>
                <tr>
                  <th scope="col">Person</th>
                  @for (c of columns; track c.head) {
                    <th scope="col" class="num">{{ c.head }}</th>
                  }
                  <th scope="col" class="num">On-time %</th>
                  <th scope="col" class="num">Avg days late</th>
                </tr>
              </thead>
              <tbody>
                @for (p of visible(); track p.userId) {
                  <tr>
                    <th scope="row">
                      <button type="button" class="sc-name" (click)="openPerson(p)"
                              [attr.aria-label]="'All figures of ' + p.userName">{{ p.userName }}</button>
                    </th>
                    @for (c of columns; track c.head) {
                      <td class="num">
                        @if (c.value(p) > 0) {
                          <button type="button" class="sc-count" [class]="c.tone ? 'sc-count sc-count--' + c.tone : 'sc-count'"
                                  [attr.aria-label]="c.value(p) + ' ' + c.noun + ' — ' + p.userName" (click)="open(c.drill(p, d))">{{ c.value(p) }}</button>
                        } @else {
                          <span class="sc-zero">0</span>
                        }
                      </td>
                    }
                    <td class="num">{{ pct(p.onTimeRate) }}</td>
                    <td class="num">{{ p.avgDaysLate ?? '—' }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (d.people.length > topN()) {
            <button type="button" class="sc-toggle" (click)="expanded.set(!expanded())">
              {{ expanded() ? 'Show fewer' : 'Show all ' + d.people.length }}
              <i class="bi" [class.bi-chevron-up]="expanded()" [class.bi-chevron-down]="!expanded()" aria-hidden="true"></i>
            </button>
          }
        }
        <app-staff-period-note [data]="d" (drill)="open($event)" />
      }
    </app-dash-panel>
  `,
  styleUrls: ['../styles/table-widget.scss', './staff-scorecard-widget.component.scss'],
})
export class StaffScorecardWidgetComponent extends DashboardWidget<StaffPerformanceData> {
  readonly key: WidgetKey = 'staff.scorecard';
  readonly pct = pct;

  readonly columns: readonly CountColumn[] = [
    { head: 'Assigned',  noun: 'assigned in the period',  value: p => p.assigned,  drill: measure('assigned') },
    { head: 'Completed', noun: 'completed in the period', value: p => p.completed, drill: measure('completed') },
    { head: 'On time',   noun: 'completed on time',       value: p => p.onTime,    drill: measure('onTime'), tone: 'good' },
    { head: 'Late',      noun: 'completed late',          value: p => p.late,      drill: measure('late'), tone: 'bad' },
    { head: 'Overdue',   noun: 'overdue now',             value: p => p.overdue,   drill: p => overdueDrill(p), tone: 'bad' },
    { head: 'Open',      noun: 'open now',                value: p => p.open,      drill: p => openDrill(p) },
  ];

  readonly topN     = computed(() => this.setting('topN'));
  readonly expanded = signal(false);
  readonly visible  = computed(() => {
    const people = this.data()?.people ?? [];
    return this.expanded() ? people : people.slice(0, this.topN());
  });

  openPerson(p: StaffMember): void {
    const d = this.data();
    if (d) this.open(personDrill(p, d));
  }
}
