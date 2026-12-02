import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';

import { MilestoneRow } from '../../../../core/models/dashboard-analytics.model';
import { ProjectMilestonesData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { milestoneDrillRow } from '../drill-rows';

/** `projects.milestones` — milestone figures and the open milestones that are late or due within 30 days; `topN` rows. */
@Component({
  selector: 'app-projects-milestones-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, DashPanelComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Milestones" subtitle="Late, or due within 30 days" icon="bi bi-signpost-split">
      <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openMilestones(false)">
        View all
      </button>
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Milestones could not be loaded." (retry)="retry.emit()" />
      } @else if (data(); as d) {
        <div class="ms-summary">
          <button type="button" class="ms-pill" (click)="openMilestones(false)">
            <strong>{{ d.milestonesCompleted }}/{{ d.milestonesTotal }}</strong><span>completed</span>
          </button>
          <button type="button" class="ms-pill" [class.ms-pill--bad]="d.milestonesDelayed > 0" (click)="openMilestones(true)">
            <strong>{{ d.milestonesDelayed }}</strong><span>late</span>
          </button>
          <button type="button" class="ms-pill" (click)="openMilestones(false)">
            <strong>{{ d.milestonesDueSoon }}</strong><span>due in 30 days</span>
          </button>
        </div>

        @if (d.milestones.length === 0) {
          <p class="panel-empty">No milestones are late or due soon.</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table">
              <thead>
                <tr>
                  <th>Milestone</th>
                  <th>Status</th>
                  <th class="num">Due</th>
                </tr>
              </thead>
              <tbody>
                @for (m of d.milestones.slice(0, topN()); track m.id) {
                  <tr (click)="goToMilestone(m)">
                    <td>
                      <div class="cell-title">
                        <a [routerLink]="['/projects', m.projectId, 'milestones', m.id]" (click)="$event.stopPropagation()">{{ m.name }}</a>
                        <small>{{ m.projectName }}</small>
                      </div>
                    </td>
                    <td>
                      <span class="chip" [class.chip--bad]="m.isLate" [class.chip--brand]="!m.isLate">{{ m.isLate ? 'Late' : m.statusLabel }}</span>
                    </td>
                    <td class="num">{{ m.plannedDueDate | date:'MMM d, y' }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './projects-milestones-widget.component.scss',
})
export class ProjectsMilestonesWidgetComponent extends DashboardWidget<ProjectMilestonesData> {
  readonly key: WidgetKey = 'projects.milestones';
  private readonly router = inject(Router);

  readonly topN = computed(() => this.setting('topN'));

  openMilestones(lateOnly: boolean): void {
    const rows = (this.data()?.milestones ?? []).filter(m => !lateOnly || m.isLate);
    this.open({
      kind: 'rows',
      title: lateOnly ? 'Late milestones' : 'Late and upcoming milestones',
      subtitle: lateOnly ? undefined : 'Open milestones that are late or due within 30 days',
      rows: rows.map(milestoneDrillRow),
      emptyText: 'No milestones need attention.',
    });
  }

  goToMilestone(m: MilestoneRow): void {
    this.router.navigate(['/projects', m.projectId, 'milestones', m.id]);
  }
}
