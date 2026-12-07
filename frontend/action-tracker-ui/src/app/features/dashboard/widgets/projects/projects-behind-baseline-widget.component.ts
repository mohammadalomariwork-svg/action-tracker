import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';

import { BehindBaselineData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DrillNext, DrillRow } from '../../shared/drilldown.model';
import { milestoneItemsNext, projectMilestonesNext } from '../drill-levels';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';

/** One line of the table: a project or one of its milestones. */
interface SlipRow {
  id: string;
  kind: 'Project' | 'Milestone';
  code: string;
  name: string;
  /** Workspace of a project; project of a milestone. */
  context: string;
  baseline: string;
  planned: string;
  slipDays: number;
  link: unknown[];
  /** WO-2026-11 D-5: a project leads to its milestones, a milestone to its action items. */
  next: DrillNext;
}

const day = (iso: string) => new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });

/**
 * `projects.behind-baseline` (WO-2026-11 D-2) — Active and On Hold projects, and their
 * open milestones, whose planned end now lies after the baseline end, with the number
 * of days. Health counts from planned dates, so a project whose end a manager moved
 * later stops counting as delayed; this keeps the slip visible. Most days behind first;
 * `topN` rows, "View all" lists every one.
 */
@Component({
  selector: 'app-projects-behind-baseline-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, DashPanelComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Behind baseline" subtitle="Planned end later than the baseline end, most days behind first" icon="bi bi-calendar-x">
      @if (rows().length > 0) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openAll()">View all {{ rows().length }}</button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="The baseline comparison could not be loaded." (retry)="retry.emit()" />
      } @else if (rows().length === 0) {
        <p class="panel-empty">No project or milestone is behind its baseline.</p>
      } @else {
        <div class="dash-table-wrap">
          <table class="dash-table">
            <thead>
              <tr>
                <th>Project or milestone</th>
                <th class="num">Baseline end</th>
                <th class="num">Planned end</th>
                <th class="num">Behind</th>
              </tr>
            </thead>
            <tbody>
              @for (r of rows().slice(0, topN()); track r.kind + r.id) {
                <tr (click)="go(r)">
                  <td>
                    <div class="cell-title">
                      <a [routerLink]="r.link" (click)="$event.stopPropagation()">{{ r.name }}</a>
                      <small>{{ r.kind }} · {{ r.code }} · {{ r.context }}</small>
                    </div>
                  </td>
                  <td class="num">{{ r.baseline | date:'MMM d, y' }}</td>
                  <td class="num">{{ r.planned | date:'MMM d, y' }}</td>
                  <td class="num"><span class="chip chip--bad">{{ r.slipDays }}d</span></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </app-dash-panel>
  `,
  styleUrl: './projects-behind-baseline-widget.component.scss',
})
export class ProjectsBehindBaselineWidgetComponent extends DashboardWidget<BehindBaselineData> {
  readonly key: WidgetKey = 'projects.behind-baseline';
  private readonly router = inject(Router);

  readonly topN = computed(() => this.setting('topN'));

  /** Projects and milestones together, most days behind first (a project before its milestones on a tie). */
  readonly rows = computed<SlipRow[]>(() => {
    const d = this.data();
    if (!d) return [];
    const projects: SlipRow[] = d.projects.map(p => ({
      id: p.id, kind: 'Project', code: p.code, name: p.name, context: p.workspaceTitle,
      baseline: p.baselineEndDate, planned: p.plannedEndDate, slipDays: p.slipDays, link: ['/projects', p.id],
      next: projectMilestonesNext(p.id, p.name),
    }));
    const milestones: SlipRow[] = d.milestones.map(m => ({
      id: m.id, kind: 'Milestone', code: m.code, name: m.name, context: m.projectName,
      baseline: m.baselineDueDate, planned: m.plannedDueDate, slipDays: m.slipDays,
      link: ['/projects', m.projectId, 'milestones', m.id],
      next: milestoneItemsNext(m.projectId, m.id, m.name),
    }));
    return [...projects, ...milestones].sort((a, b) => b.slipDays - a.slipDays);
  });

  openAll(): void {
    this.open({
      kind: 'rows', title: 'Behind baseline', subtitle: 'Planned end later than the baseline end',
      rows: this.rows().map(r => this.drillRow(r)), emptyText: 'Nothing is behind its baseline.',
    });
  }

  go(r: SlipRow): void {
    this.router.navigate(r.link);
  }

  private drillRow(r: SlipRow): DrillRow {
    return {
      code: r.code,
      title: r.name,
      subtitle: `${r.kind} · ${r.context}`,
      badge: `${r.slipDays}d behind`,
      badgeTone: 'bad',
      meta: `Baseline ${day(r.baseline)} → ${day(r.planned)}`,
      link: r.link,
      next: r.next,
    };
  }
}
