import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { ActionsByTagData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RankedBarsComponent, RankedItem } from '../../shared/ranked-bars.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { stateRanked } from '../widget-charts';

/**
 * `actions.by-tag` (WO-2026-11 D-2) — action items per custom tag, completed / open /
 * overdue. One row per tag id: tags belong to one workspace, so two tags of the same
 * name are two rows, each with its workspace. The server names only tags of workspaces
 * the viewer sees. A row opens its items through the tag filter (by id).
 */
@Component({
  selector: 'app-actions-by-tag-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RankedBarsComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Action items by tag" subtitle="Items per tag, most first — select a tag to see its items" icon="bi bi-tags">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Tags could not be loaded." (retry)="retry.emit()" />
      } @else {
        <app-ranked-bars [items]="items()" [limit]="topN()" (pick)="openTag($event)"
                         emptyText="No action item carries a tag yet." />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/list-widget.scss',
})
export class ActionsByTagWidgetComponent extends DashboardWidget<ActionsByTagData> {
  readonly key: WidgetKey = 'actions.by-tag';

  readonly topN  = computed(() => this.setting('topN'));
  readonly items = computed(() =>
    stateRanked((this.data()?.tags ?? []).map(t => ({
      id: t.tagId, label: t.name, sublabel: t.workspaceTitle,
      total: t.total, open: t.open, completed: t.completed, overdue: t.overdue,
    }))));

  openTag(item: RankedItem): void {
    this.open({ kind: 'actions', scope: 'all', title: `Tag: ${item.label}`,
      subtitle: `${item.total} action items in ${item.sublabel}`, filter: { tagIds: [item.id] } });
  }
}
