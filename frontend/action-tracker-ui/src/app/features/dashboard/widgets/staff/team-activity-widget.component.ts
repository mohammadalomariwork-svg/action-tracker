import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { RouterLink } from '@angular/router';

import { TeamData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RankedBarsComponent, RankedItem } from '../../shared/ranked-bars.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { stateRanked } from '../widget-charts';
import { memberActions } from '../action-drills';

/** `staff.team-activity` — action items per person, busiest first (the Overview's panel); `topN` people shown. */
@Component({
  selector: 'app-team-activity-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DashPanelComponent, RankedBarsComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Team Activity" subtitle="Action items per person, busiest first — select a person to see theirs" icon="bi bi-people">
      <a panelActions routerLink="/dashboard/actions" class="panel-link">More <i class="bi bi-arrow-right" aria-hidden="true"></i></a>

      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Team activity could not be loaded." (retry)="retry.emit()" />
      } @else {
        <app-ranked-bars [items]="items()" [avatars]="true" [limit]="topN()" (pick)="openMember($event)"
                         emptyText="No one has action items assigned yet." />
      }
    </app-dash-panel>
  `,
  styleUrl: './team-activity-widget.component.scss',
})
export class TeamActivityWidgetComponent extends DashboardWidget<TeamData> {
  readonly key: WidgetKey = 'staff.team-activity';

  readonly topN  = computed(() => this.setting('topN'));
  readonly items = computed(() =>
    stateRanked((this.data()?.team ?? []).map(m => ({ id: m.userId, label: m.userName, ...m }))));

  openMember(item: RankedItem): void {
    this.open(memberActions(item));
  }
}
