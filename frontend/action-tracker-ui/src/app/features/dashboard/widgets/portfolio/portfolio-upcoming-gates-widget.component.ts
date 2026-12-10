import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router } from '@angular/router';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { PortfolioMilestoneRef, PortfolioUpcomingGatesData } from '../../../../models/portfolio-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardNavigator } from '../../dashboard-view/dashboard-navigator';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { forecastTone } from '../drill-rows';
import { PortfolioMessageComponent, isReady, milestonesBehind, readyNote } from './portfolio-parts';

/**
 * `portfolio.upcoming-gates` (WO-2026-12 W-1) — gates and key milestones (or, by the setting, every milestone) due in
 * the next `daysAhead` days, and the overdue ones not done, overdue first. A row opens the milestone's page; "View all N"
 * and, when the dashboard has a roadmap target, "Open roadmap" sit in the panel's header.
 */
@Component({
  selector: 'app-portfolio-upcoming-gates-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel [title]="title()" [subtitle]="subtitle()" icon="bi bi-signpost-2">
      @if (viewAll(); as n) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openAll()">View all {{ n }}</button>
      }
      @if (roadmap()) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openRoadmap()">
          Open roadmap <i class="bi bi-arrow-right" aria-hidden="true"></i>
        </button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Milestones could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.milestones.length === 0) {
          <p class="panel-empty">{{ d.allMilestones ? 'No milestone' : 'No gate or key milestone' }} is due in the next {{ d.daysAhead }} days or overdue.</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table">
              <caption class="visually-hidden">{{ title() }}, overdue first</caption>
              <thead>
                <tr>
                  <th scope="col">Date</th>
                  <th scope="col">Milestone</th>
                  <th scope="col">Project</th>
                  @if (d.hasDepartments) { <th scope="col">Department</th> }
                  <th scope="col">Forecast</th>
                </tr>
              </thead>
              <tbody>
                @for (m of shown(); track m.id) {
                  <tr (click)="openMilestone(m)">
                    <td class="text-nowrap">{{ m.plannedDueDate | date:'MMM d, y' }}</td>
                    <th scope="row">
                      <div class="cell-title">
                        <button type="button" class="row-btn" (click)="openMilestone(m); $event.stopPropagation()">{{ m.name }}</button>
                        <small>
                          @if (m.isGate) { <span class="ms-mark"><i class="bi bi-diamond-fill" aria-hidden="true"></i>Gate</span> }
                          @if (m.isKeyMilestone) { <span class="ms-mark"><i class="bi bi-star-fill" aria-hidden="true"></i>Key</span> }
                          {{ m.code }}
                        </small>
                      </div>
                    </th>
                    <td><div class="cell-title"><span>{{ m.projectName }}</span><small>{{ m.projectCode }}</small></div></td>
                    @if (d.hasDepartments) { <td>{{ m.departmentName ?? '—' }}</td> }
                    <td><span class="chip" [class]="'chip chip--' + tone(m)">{{ m.forecastLabel ?? '—' }}</span></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (note(); as n) { <app-portfolio-message [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './portfolio-table.scss',
})
export class PortfolioUpcomingGatesWidgetComponent extends DashboardWidget<PortfolioUpcomingGatesData> {
  readonly key: WidgetKey = 'portfolio.upcoming-gates';
  private readonly router = inject(Router);
  private readonly navigator = inject(DashboardNavigator, { optional: true });

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  readonly topN  = computed(() => this.setting('topN'));
  readonly shown = computed(() => (this.data()?.milestones ?? []).slice(0, this.topN()));
  /**
   * "View all N" when not every milestone is drawn; 0 = none. Each header button is the only element of its own `@if`
   * block, so it is projected into the panel's header — inside a nested block Angular would draw it in the panel's body.
   */
  readonly viewAll = computed(() => {
    const d = this.data();
    return d && this.ready() && d.total > this.shown().length ? d.total : 0;
  });
  readonly roadmap = computed(() => !!this.navigator?.roadmap());
  readonly title = computed(() => this.data()?.allMilestones ? 'Upcoming milestones' : 'Upcoming gates and key milestones');
  readonly subtitle = computed(() => {
    const d = this.data();
    const days = d?.daysAhead ?? this.setting('daysAhead');
    return d && d.overdue > 0 ? `Next ${days} days · ${d.overdue} overdue` : `Next ${days} days, and any overdue`;
  });

  readonly tone = forecastTone;

  /** The milestone's page in its project. */
  openMilestone(m: PortfolioMilestoneRef): void {
    this.router.navigate(['/projects', m.projectId, 'milestones', m.id]);
  }

  openAll(): void {
    const d = this.data();
    if (d) this.open(milestonesBehind(this.title(), this.subtitle(), d.milestones));
  }

  openRoadmap(): void {
    this.open({ kind: 'dashboard', target: 'roadmap' });
  }
}
