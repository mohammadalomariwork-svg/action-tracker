import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';

import { ProjectRow } from '../../../../core/models/dashboard-analytics.model';
import { ProjectRowsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { healthTone } from '../drill-rows';
import { allProjectsDrill } from '../project-groups';

/**
 * `projects.attention` — projects in the server's order (delayed, then at risk, then by
 * end date); `topN` rows, "View all" lists every one. WO-2026-15 PC-1: Completion (the planned
 * window passed in working days) as the bar, Actions done beside it.
 */
@Component({
  selector: 'app-projects-attention-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, DashPanelComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Projects needing attention first" subtitle="Delayed, then at risk, then by end date" icon="bi bi-list-ol">
      @if (data(); as d) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openAll()">
          View all {{ d.projects.length }}
        </button>
      }
      @if (blank()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Projects could not be loaded."
                           emptyText="No projects to report on yet." (retry)="retry.emit()" />
      } @else if (data(); as d) {
        <div class="dash-table-wrap">
          <table class="dash-table">
            <thead>
              <tr>
                <th>Project</th>
                <th>Health</th>
                <th>Completion</th>
                <th class="num">Actions done</th>
                <th class="num">Ends</th>
              </tr>
            </thead>
            <tbody>
              @for (p of d.projects.slice(0, topN()); track p.id) {
                <tr (click)="goToProject(p)">
                  <td>
                    <div class="cell-title">
                      <a [routerLink]="['/projects', p.id]" (click)="$event.stopPropagation()">{{ p.name }}</a>
                      <small>{{ p.code }} · {{ p.workspaceTitle }}</small>
                    </div>
                  </td>
                  <td><span class="chip" [class]="'chip--' + healthTone(p.health)">{{ p.healthLabel }}</span></td>
                  <td>
                    <div class="pbar">
                      <span class="pbar__track"><span class="pbar__fill" [class]="'pbar__fill--' + healthTone(p.health)" [style.width.%]="p.timeCompletion"></span></span>
                      <span class="pbar__val">{{ pct(p.timeCompletion) }}</span>
                    </div>
                  </td>
                  <td class="num">{{ pct(p.progress) }}</td>
                  <td class="num">{{ p.plannedEndDate | date:'MMM d, y' }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/table-widget.scss',
})
export class ProjectsAttentionWidgetComponent extends DashboardWidget<ProjectRowsData> {
  readonly key: WidgetKey = 'projects.attention';
  private readonly router = inject(Router);
  readonly pct = pct;
  readonly healthTone = healthTone;

  readonly topN = computed(() => this.setting('topN'));

  openAll(): void {
    this.open(allProjectsDrill(this.data()?.projects ?? []));
  }

  goToProject(p: ProjectRow): void {
    this.router.navigate(['/projects', p.id]);
  }
}
