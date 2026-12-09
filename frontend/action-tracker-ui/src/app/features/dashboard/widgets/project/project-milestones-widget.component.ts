import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router } from '@angular/router';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { ProjectMilestoneWidgetRow, ProjectMilestonesWidgetData } from '../../../../models/project-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { forecastTone } from '../drill-rows';
import { PortfolioMessageComponent } from '../portfolio/portfolio-parts';
import { projectSentence, projectShown, projectSubtitle, workingDaysWords } from './project-parts';

/**
 * `project.milestones` (WO-2026-12 W-3) — each milestone of the project with its baseline, forecast, variance in
 * working days, % done and status; gates and key milestones marked, "Added after approval" without a variance (none sent). The
 * settings keep gates and key milestones only and add the phase column. A row opens the milestone's page.
 */
@Component({
  selector: 'app-project-milestones-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel [title]="title()" [subtitle]="subtitle()" icon="bi bi-signpost-2">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Milestones could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!shown()) {
          <app-portfolio-message [text]="sentence()" />
        } @else if (d.milestones.length === 0) {
          <p class="panel-empty">{{ d.keyOnly ? 'This project has no gate or key milestone.' : 'This project has no milestone yet.' }}</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table pw-ms">
              <caption class="visually-hidden">{{ title() }} of {{ d.project?.name }}, by planned due date</caption>
              <thead>
                <tr>
                  <th scope="col">Milestone</th>
                  @if (d.showPhase) { <th scope="col">Phase</th> }
                  <th scope="col">Baseline</th>
                  <th scope="col">Forecast</th>
                  <th scope="col">Variance</th>
                  <th scope="col">% done</th>
                  <th scope="col">Status</th>
                </tr>
              </thead>
              <tbody>
                @for (m of d.milestones; track m.id) {
                  <tr (click)="openMilestone(m)">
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
                    @if (d.showPhase) { <td>{{ m.phaseLabel ?? 'No phase' }}</td> }
                    <td>
                      @if (m.addedAfterApproval) { <span class="chip">Added after approval</span> }
                      @else if (m.baselineDueDate) { <span class="text-nowrap">{{ m.baselineDueDate | date:'MMM d, y':'UTC' }}</span> }
                      @else { — }
                    </td>
                    <td>
                      <div class="cell-title">
                        <span class="text-nowrap">{{ (m.actualCompletionDate ?? m.plannedDueDate) | date:'MMM d, y':'UTC' }}</span>
                        @if (m.forecastLabel) { <small><span [class]="'chip chip--' + tone(m)">{{ m.forecastLabel }}</span></small> }
                      </div>
                    </td>
                    <td [class.pw-bad]="(m.varianceWorkingDays ?? 0) > 0">{{ variance(m) }}</td>
                    <td>
                      <span class="pbar" [attr.aria-label]="m.completion + '% done'">
                        <span class="pbar__track" aria-hidden="true"><span class="pbar__fill" [style.width.%]="clamp(m.completion)"></span></span>
                        <span class="pbar__val">{{ m.completion }}%</span>
                      </span>
                    </td>
                    <td>{{ m.statusLabel }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './project-widget.scss',
})
export class ProjectMilestonesWidgetComponent extends DashboardWidget<ProjectMilestonesWidgetData> {
  readonly key: WidgetKey = 'project.milestones';
  private readonly router = inject(Router);

  readonly shown    = computed(() => projectShown(this.data()));
  readonly sentence = computed(() => projectSentence(this.data()));
  readonly subtitle = computed(() => projectSubtitle(this.data()));
  readonly title    = computed(() => this.data()?.keyOnly ? 'Gates and key milestones' : 'Milestones');
  readonly tone     = (m: ProjectMilestoneWidgetRow) => forecastTone({ forecast: m.forecast, overdue: m.forecast === 'Overdue' });

  /** "+5 wd" / "On baseline" / "—" — the server sends no variance for a milestone added after approval or without a baseline. */
  variance(m: ProjectMilestoneWidgetRow): string {
    if (m.varianceWorkingDays == null) return '—';
    return workingDaysWords(m.varianceWorkingDays) ?? '—';
  }

  clamp(n: number): number {
    return Math.min(100, Math.max(0, n));
  }

  /** The milestone's page in its project. */
  openMilestone(m: ProjectMilestoneWidgetRow): void {
    const p = this.data()?.project;
    if (p) this.router.navigate(['/projects', p.id, 'milestones', m.id]);
  }
}
