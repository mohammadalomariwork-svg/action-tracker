import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { TeamData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RankedBarsComponent, RankedItem } from '../../shared/ranked-bars.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { stateRanked } from '../widget-charts';
import { memberActions } from '../action-drills';

/** `staff.workload` — action items per person, busiest first (the Action Items dashboard's panel); `topN` people shown. */
@Component({
  selector: 'app-team-workload-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RankedBarsComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Team workload" subtitle="Action items per person, busiest first" icon="bi bi-people">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Team workload could not be loaded." (retry)="retry.emit()" />
      } @else {
        <app-ranked-bars [items]="items()" [avatars]="true" [limit]="topN()" (pick)="openMember($event)"
                         emptyText="No one has action items assigned yet." />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/list-widget.scss',
})
export class TeamWorkloadWidgetComponent extends DashboardWidget<TeamData> {
  readonly key: WidgetKey = 'staff.workload';

  readonly topN  = computed(() => this.setting('topN'));
  readonly items = computed(() =>
    stateRanked((this.data()?.team ?? []).map(m => ({ id: m.userId, label: m.userName, ...m }))));

  openMember(item: RankedItem): void {
    this.open(memberActions(item));
  }
}
