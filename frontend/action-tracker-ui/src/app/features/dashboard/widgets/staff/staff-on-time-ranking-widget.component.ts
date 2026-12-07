import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { StaffPerformanceData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RankedBarsComponent, RankedItem } from '../../shared/ranked-bars.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { StaffPeriodNoteComponent } from './staff-period-note.component';
import { personDrill } from './staff-drills';

/**
 * `staff.on-time-ranking` (WO-2026-11 D-5) — people with a completion judged in the period, highest
 * on-time % first (the server's order); `topN` before "Show all". A person opens their figures.
 */
@Component({
  selector: 'app-staff-on-time-ranking-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RankedBarsComponent, WidgetStatusComponent, StaffPeriodNoteComponent],
  template: `
    <app-dash-panel title="On-time completion by person" subtitle="Share of the completions judged that finished by the planned end"
                    icon="bi bi-stopwatch">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="On-time completion could not be loaded." (retry)="retry.emit()" />
      } @else if (data(); as d) {
        <app-ranked-bars [items]="items()" [avatars]="true" [limit]="topN()" (pick)="openPerson($event)"
                         [emptyText]="'No completion was judged in the last ' + d.periodDays + ' days.'" />
        <app-staff-period-note [data]="d" (drill)="open($event)" />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/list-widget.scss',
})
export class StaffOnTimeRankingWidgetComponent extends DashboardWidget<StaffPerformanceData> {
  readonly key: WidgetKey = 'staff.on-time-ranking';

  readonly topN  = computed(() => this.setting('topN'));
  readonly items = computed<RankedItem[]>(() =>
    (this.data()?.people ?? []).map(p => ({
      id: p.userId,
      label: p.userName,
      sublabel: `${p.onTime} of ${p.onTime + p.late} on time`,
      total: p.onTime + p.late,
      segments: [
        { value: p.onTime, tone: 'good', label: 'On time' },
        { value: p.late,   tone: 'bad',  label: 'Late' },
      ],
      trailing: pct(p.onTimeRate),
    })));

  openPerson(item: RankedItem): void {
    const d = this.data();
    const member = d?.people.find(p => p.userId === item.id);
    if (d && member) this.open(personDrill(member, d));
  }
}
