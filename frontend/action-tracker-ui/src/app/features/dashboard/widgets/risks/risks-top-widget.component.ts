import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';

import { DashboardRiskRow, TopRisksData, WidgetKey } from '../../../../models/dashboard-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { ratingTone, riskDrillRow } from './risk-rows';

/**
 * `risks.top-open` (WO-2026-11 D-2) — the highest-scored active risks (every status but
 * Closed), then by due date; `topN` rows, "View all" lists every one.
 */
@Component({
  selector: 'app-risks-top-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, DashPanelComponent, WidgetStatusComponent],
  template: `
    <app-dash-panel title="Top active risks" subtitle="Highest score first — every status but Closed" icon="bi bi-exclamation-octagon">
      @if ((data()?.total ?? 0) > 0) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openAll()">View all {{ data()!.total }}</button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Risks could not be loaded." (retry)="retry.emit()" />
      } @else if (!data() || data()!.risks.length === 0) {
        <p class="panel-empty">No active risks.</p>
      } @else {
        <div class="dash-table-wrap">
          <table class="dash-table">
            <thead>
              <tr>
                <th>Risk</th>
                <th>Rating</th>
                <th class="num">Score</th>
                <th>Status</th>
                <th class="num">Due</th>
              </tr>
            </thead>
            <tbody>
              @for (r of data()!.risks.slice(0, topN()); track r.id) {
                <tr (click)="go(r)">
                  <td>
                    <div class="cell-title">
                      <a [routerLink]="['/projects', r.projectId, 'risks', r.id]" (click)="$event.stopPropagation()">{{ r.title }}</a>
                      <small>{{ r.code }} · {{ r.projectName }}</small>
                    </div>
                  </td>
                  <td><span class="chip" [class]="'chip--' + ratingTone(r.rating)">{{ r.ratingLabel }}</span></td>
                  <td class="num">{{ r.score }}</td>
                  <td>{{ r.statusLabel }}</td>
                  <td class="num">
                    @if (r.dueDate) {
                      <span class="risk-due">{{ r.dueDate | date:'MMM d, y' }}</span>
                      @if (r.isOverdue) { <span class="chip chip--bad">Overdue</span> }
                    } @else {
                      <span class="risk-due--none">—</span>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </app-dash-panel>
  `,
  styleUrl: './risks-widget.scss',
})
export class RisksTopWidgetComponent extends DashboardWidget<TopRisksData> {
  readonly key: WidgetKey = 'risks.top-open';
  private readonly router = inject(Router);
  readonly ratingTone = ratingTone;

  readonly topN = computed(() => this.setting('topN'));

  openAll(): void {
    this.open({ kind: 'rows', title: 'Active risks', subtitle: 'Every status but Closed, highest score first',
      rows: (this.data()?.risks ?? []).map(riskDrillRow), emptyText: 'No active risks.' });
  }

  go(r: DashboardRiskRow): void {
    this.router.navigate(['/projects', r.projectId, 'risks', r.id]);
  }
}
