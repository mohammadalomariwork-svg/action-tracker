import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { StaffOverdueData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RankedBarsComponent, RankedItem } from '../../shared/ranked-bars.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { SCOPE_NOTE, overdueDrill } from './staff-drills';

/**
 * `staff.overdue-by-person` (WO-2026-11 D-5) — people with overdue action items today, most first
 * (the server's order); `topN` before "Show all". A person opens their overdue items by status.
 */
@Component({
  selector: 'app-staff-overdue-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RankedBarsComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Overdue by person" subtitle="Open action items past their planned end, today" icon="bi bi-alarm">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Overdue items could not be loaded." (retry)="retry.emit()" />
      } @else {
        <app-ranked-bars [items]="items()" [avatars]="true" [limit]="topN()" (pick)="openPerson($event)"
                         emptyText="No one has overdue action items." />
        <p class="staff-scope">{{ scope }}</p>
      }
    </app-dash-panel>
  `,
  styles: [`
    :host { display: contents; }
    .staff-scope { margin: 12px 0 0; font-size: 12px; line-height: 1.45; color: var(--t2); }
  `],
})
export class StaffOverdueWidgetComponent extends DashboardWidget<StaffOverdueData> {
  readonly key: WidgetKey = 'staff.overdue-by-person';
  readonly scope = SCOPE_NOTE;

  readonly topN  = computed(() => this.setting('topN'));
  readonly items = computed<RankedItem[]>(() =>
    (this.data()?.people ?? []).map(p => ({
      id: p.userId,
      label: p.userName,
      sublabel: p.maxDaysOverdue ? `the oldest ${p.maxDaysOverdue} day${p.maxDaysOverdue === 1 ? '' : 's'} late` : undefined,
      total: p.overdue,
      segments: [{ value: p.overdue, tone: 'bad', label: 'Overdue' }],
    })));

  openPerson(item: RankedItem): void {
    const member = this.data()?.people.find(p => p.userId === item.id);
    if (member) this.open(overdueDrill(member));
  }
}
