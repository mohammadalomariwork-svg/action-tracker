import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';

import { StrategyProjectsData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { healthTone, projectDrillRow } from '../drill-rows';
import { strategyEmptyText } from '../widget-empty';

/**
 * `strategy.projects` — projects linked to the objectives in scope, with health, Completion (the planned window passed in
 * working days) and Actions done (WO-2026-15 PC-1); `topN` rows.
 */
@Component({
  selector: 'app-strategy-projects-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DashPanelComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Strategic projects" subtitle="Delivery of the projects linked to these objectives" icon="bi bi-kanban">
      @if (data(); as d) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openProjects()">View all {{ d.projectRows.length }}</button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Strategic projects could not be loaded." (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (d.projectRows.length === 0) {
          <p class="panel-empty">{{ emptyText() }}</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table">
              <thead>
                <tr>
                  <th>Project</th>
                  <th>Health</th>
                  <th>Completion</th>
                  <th class="num">Actions done</th>
                </tr>
              </thead>
              <tbody>
                @for (p of d.projectRows.slice(0, topN()); track p.id) {
                  <tr (click)="goToProject(p.id)">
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
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }
    </app-dash-panel>
  `,
  styleUrl: '../styles/table-widget.scss',
})
export class StrategyProjectsWidgetComponent extends DashboardWidget<StrategyProjectsData> {
  readonly key: WidgetKey = 'strategy.projects';
  readonly emptyText = computed(() => strategyEmptyText(this.data(), 'No strategic projects are linked to these objectives yet.'));
  private readonly router = inject(Router);
  readonly pct = pct;
  readonly healthTone = healthTone;

  readonly topN = computed(() => this.setting('topN'));

  openProjects(): void {
    this.open({ kind: 'rows', title: 'Strategic projects', subtitle: 'Linked to the objectives in scope',
      rows: (this.data()?.projectRows ?? []).map(projectDrillRow), emptyText: 'No strategic projects are linked yet.' });
  }

  goToProject(id: string): void {
    this.router.navigate(['/projects', id]);
  }
}
