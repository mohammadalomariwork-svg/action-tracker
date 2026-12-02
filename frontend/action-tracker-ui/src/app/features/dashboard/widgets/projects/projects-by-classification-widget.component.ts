import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { ProjectsByClassificationData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RankedBarsComponent, RankedItem } from '../../shared/ranked-bars.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { projectsDrill } from '../project-groups';

/** Id of the "Not classified" row (its classification id is null). */
const UNCLASSIFIED = 'unclassified';

/**
 * `projects.by-classification` (WO-2026-11 D-2) — projects by their workspace's internal
 * classification (P-1), each row split by health like "By workspace"; "Not classified"
 * comes last. A row lists exactly the projects it counted (the server sends their ids).
 */
@Component({
  selector: 'app-projects-by-classification-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RankedBarsComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Projects by internal classification" subtitle="Project health in each classification — select one to see its projects"
                    icon="bi bi-bookmarks">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Projects could not be loaded." (retry)="retry.emit()" />
      } @else {
        <app-ranked-bars [items]="items()" (pick)="openGroup($event)" emptyText="No projects to group yet." />
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/list-widget.scss',
})
export class ProjectsByClassificationWidgetComponent extends DashboardWidget<ProjectsByClassificationData> {
  readonly key: WidgetKey = 'projects.by-classification';

  readonly items = computed<RankedItem[]>(() =>
    (this.data()?.groups ?? []).map(g => ({
      id: g.classificationId ?? UNCLASSIFIED,
      label: g.name,
      sublabel: [g.workspaceTitle, g.isActive ? null : 'inactive'].filter(Boolean).join(' · ') || undefined,
      total: g.total,
      segments: [
        { value: g.completed,   tone: 'brand',   label: 'Completed' },
        { value: g.onTrack,     tone: 'good',    label: 'On track' },
        { value: g.atRisk,      tone: 'warn',    label: 'At risk' },
        { value: g.delayed,     tone: 'bad',     label: 'Delayed' },
        { value: g.notUnderWay, tone: 'neutral', label: 'Not under way' },
      ],
    })));

  openGroup(item: RankedItem): void {
    const group = (this.data()?.groups ?? []).find(g => (g.classificationId ?? UNCLASSIFIED) === item.id);
    if (!group) return;
    const ids = new Set(group.projectIds);
    this.open(projectsDrill(group.name, (this.data()?.projects ?? []).filter(p => ids.has(p.id)),
      group.classificationId ? `${group.total} projects with this classification` : `${group.total} projects without an internal classification`));
  }
}
