import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { PortfolioDepartmentHealthData, PortfolioDepartmentHealthRow } from '../../../../models/portfolio-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RagMixComponent } from '../../shared/rag.component';
import { pct } from '../../shared/chart-theme';
import { DashboardNavigator } from '../../dashboard-view/dashboard-navigator';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import {
  PortfolioMessageComponent, isReady, milestonesBehind, officeActionsDrill, plural, projectsBehind, readyNote,
} from './portfolio-parts';

/**
 * `portfolio.department-health` (WO-2026-12 W-1) — one row per department of the office, the columns chosen in the
 * `columns` setting. A department opens the dashboard's department target, else filters this dashboard; each number
 * lists its rows. "Actions done / plan" compares Actions done with the planned % (AM-11).
 */
@Component({
  selector: 'app-portfolio-department-health-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RagMixComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Department health" subtitle="Projects under way by department" icon="bi bi-diagram-3">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Department health could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.departments.length === 0) {
          @if (note(); as n) { <app-portfolio-message [text]="n" [note]="true" /> }
          <p class="panel-empty">No department has a project under way.</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table">
              <caption class="visually-hidden">Projects under way by department</caption>
              <thead>
                <tr>
                  <th scope="col">Department</th>
                  @for (c of d.columns; track c) {
                    @switch (c) {
                      @case ('type') { <th scope="col" class="num">Strategic</th><th scope="col" class="num">Operational</th> }
                      @case ('rag') { <th scope="col">RAG</th> }
                      @case ('doneVsPlan') { <th scope="col" class="num">Actions done / plan</th> }
                      @case ('milestonesNext30') { <th scope="col" class="num">Milestones 30 days</th> }
                      @case ('milestonesOverdue') { <th scope="col" class="num">Overdue milestones</th> }
                      @case ('officeOpen') { <th scope="col" class="num">Office actions</th> }
                      @case ('officeOverdue') { <th scope="col" class="num">Overdue office actions</th> }
                      @case ('trend') { <th scope="col">Trend</th> }
                    }
                  }
                </tr>
              </thead>
              <tbody>
                @for (r of d.departments; track r.key) {
                  <tr (click)="openDepartment(r)">
                    <th scope="row">
                      <div class="cell-title">
                        <button type="button" class="row-btn" (click)="openDepartment(r); $event.stopPropagation()">{{ r.name }}</button>
                        <small>{{ r.headName ? 'Head: ' + r.headName + ' · ' : '' }}{{ plural(r.underWay, 'project') }}</small>
                      </div>
                    </th>
                    @for (c of d.columns; track c) {
                      @switch (c) {
                        @case ('type') {
                          <td class="num"><button type="button" class="fig" [class.fig--zero]="r.strategic === 0"
                                  [attr.aria-label]="r.strategic + ' strategic projects in ' + r.name"
                                  (click)="openType(r, 2); $event.stopPropagation()">{{ r.strategic }}</button></td>
                          <td class="num"><button type="button" class="fig" [class.fig--zero]="r.operational === 0"
                                  [attr.aria-label]="r.operational + ' operational projects in ' + r.name"
                                  (click)="openType(r, 1); $event.stopPropagation()">{{ r.operational }}</button></td>
                        }
                        @case ('rag') {
                          <td><button type="button" class="fig" [attr.aria-label]="'RAG of ' + r.name + ': ' + r.green + ' green, ' + r.amber + ' amber, ' + r.red + ' red'"
                                      (click)="openProjects(r); $event.stopPropagation()">
                            <app-rag-mix [green]="r.green" [amber]="r.amber" [red]="r.red" [stacked]="true" />
                          </button></td>
                        }
                        @case ('doneVsPlan') {
                          <td class="num"><button type="button" class="fig" [class.fig--bad]="(r.gapPoints ?? 0) < 0"
                                  [attr.aria-label]="'Actions done against plan in ' + r.name + ': ' + doneVsPlan(r)"
                                  (click)="openCompared(r); $event.stopPropagation()">{{ doneVsPlan(r) }}</button></td>
                        }
                        @case ('milestonesNext30') {
                          <td class="num"><button type="button" class="fig" [class.fig--zero]="r.milestonesNext30 === 0"
                                  [attr.aria-label]="r.milestonesNext30 + ' milestones in the next 30 days in ' + r.name"
                                  (click)="openNext30(r); $event.stopPropagation()">{{ r.milestonesNext30 }}</button></td>
                        }
                        @case ('milestonesOverdue') {
                          <td class="num"><button type="button" class="fig" [class.fig--bad]="r.milestonesOverdue > 0" [class.fig--zero]="r.milestonesOverdue === 0"
                                  [attr.aria-label]="r.milestonesOverdue + ' overdue milestones in ' + r.name"
                                  (click)="openOverdueMilestones(r); $event.stopPropagation()">{{ r.milestonesOverdue }}</button></td>
                        }
                        @case ('officeOpen') {
                          <td class="num"><button type="button" class="fig" [class.fig--zero]="r.officeActionsOpen === 0"
                                  [attr.aria-label]="r.officeActionsOpen + ' open office actions in ' + r.name"
                                  (click)="openOfficeActions(r, false); $event.stopPropagation()">{{ r.officeActionsOpen }}</button></td>
                        }
                        @case ('officeOverdue') {
                          <td class="num"><button type="button" class="fig" [class.fig--bad]="r.officeActionsOverdue > 0" [class.fig--zero]="r.officeActionsOverdue === 0"
                                  [attr.aria-label]="r.officeActionsOverdue + ' overdue office actions in ' + r.name"
                                  (click)="openOfficeActions(r, true); $event.stopPropagation()">{{ r.officeActionsOverdue }}</button></td>
                        }
                        @case ('trend') {
                          <td><span class="trend" [class]="'trend trend--' + r.trend.toLowerCase()">
                            @if (trendIcon(r); as icon) { <i [class]="icon" aria-hidden="true"></i> }
                            {{ r.trendLabel }}
                          </span></td>
                        }
                      }
                    }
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
export class PortfolioDepartmentHealthWidgetComponent extends DashboardWidget<PortfolioDepartmentHealthData> {
  readonly key: WidgetKey = 'portfolio.department-health';
  private readonly navigator = inject(DashboardNavigator, { optional: true });
  readonly plural = plural;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));

  private projectsOf(r: PortfolioDepartmentHealthRow) {
    return (this.data()?.projects ?? []).filter(p => p.departmentKey === r.key);
  }
  private milestonesOf(r: PortfolioDepartmentHealthRow) {
    return (this.data()?.milestones ?? []).filter(m => m.departmentKey === r.key);
  }

  doneVsPlan(r: PortfolioDepartmentHealthRow): string {
    return r.compared === 0 ? 'No baseline' : `${pct(r.actionsDone)} / ${pct(r.plan)}`;
  }

  trendIcon(r: PortfolioDepartmentHealthRow): string | null {
    return r.trend === 'Worse' ? 'bi bi-arrow-down-right' : r.trend === 'Better' ? 'bi bi-arrow-up-right'
      : r.trend === 'Same' ? 'bi bi-arrow-right' : null;
  }

  /** The department target, else this dashboard filtered; where neither applies, its projects in the drawer. */
  openDepartment(r: PortfolioDepartmentHealthRow): void {
    if (this.navigator?.departmentDrillOffered()) this.open({ kind: 'dashboard', target: 'department', departmentId: r.key });
    else this.openProjects(r);
  }

  openProjects(r: PortfolioDepartmentHealthRow): void {
    this.open(projectsBehind(r.name, 'Projects under way, red first', this.projectsOf(r)));
  }
  openType(r: PortfolioDepartmentHealthRow, type: 1 | 2): void {
    const label = type === 2 ? 'Strategic' : 'Operational';
    this.open(projectsBehind(`${r.name} — ${label.toLowerCase()} projects`, `${label} projects under way`,
      this.projectsOf(r).filter(p => p.projectType === type)));
  }
  openCompared(r: PortfolioDepartmentHealthRow): void {
    this.open(projectsBehind(`${r.name} — actions done vs plan`, 'Projects with a baseline: Actions done against the planned %',
      this.projectsOf(r).filter(p => p.plannedPercent != null)));
  }
  openNext30(r: PortfolioDepartmentHealthRow): void {
    this.open(milestonesBehind(`${r.name} — milestones next 30 days`, 'Due in the next 30 days',
      this.milestonesOf(r).filter(m => m.next30)));
  }
  openOverdueMilestones(r: PortfolioDepartmentHealthRow): void {
    this.open(milestonesBehind(`${r.name} — overdue milestones`, 'Past their planned due day and not done',
      this.milestonesOf(r).filter(m => m.overdue)));
  }
  openOfficeActions(r: PortfolioDepartmentHealthRow, overdue: boolean): void {
    const d = this.data();
    if (!d) return;
    this.open(overdue
      ? officeActionsDrill(d, `${r.name} — overdue office actions`, 'Created by the office, open and overdue', { overdueOnly: true }, r.key)
      : officeActionsDrill(d, `${r.name} — office actions`, 'Created by the office, open', { openOnly: true }, r.key));
  }
}
