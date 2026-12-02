import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { ActionsByWorkspaceData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RankedBarsComponent, RankedItem } from '../../shared/ranked-bars.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { stateRanked } from '../widget-charts';
import { workspaceActions } from '../action-drills';

/** `actions.by-workspace` — each workspace's action items by state; `topN` rows before "Show all". */
@Component({
  selector: 'app-actions-by-workspace-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RankedBarsComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="By workspace" subtitle="Where the action items sit" icon="bi bi-collection">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Action items could not be loaded." (retry)="retry.emit()" />
      } @else {
        <app-ranked-bars [items]="items()" [limit]="topN()" (pick)="openWorkspace($event)"
                         emptyText="No workspaces with action items." />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/list-widget.scss',
})
export class ActionsByWorkspaceWidgetComponent extends DashboardWidget<ActionsByWorkspaceData> {
  readonly key: WidgetKey = 'actions.by-workspace';

  readonly topN  = computed(() => this.setting('topN'));
  readonly items = computed(() =>
    stateRanked((this.data()?.byWorkspace ?? []).map(w => ({ id: w.workspaceId, label: w.title, ...w }))));

  openWorkspace(item: RankedItem): void {
    this.open(workspaceActions(item));
  }
}
