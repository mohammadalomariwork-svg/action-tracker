import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { PortfolioTypeSplitData, PortfolioTypeSplitRow } from '../../../../models/portfolio-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RagMixComponent } from '../../shared/rag.component';
import { pct } from '../../shared/chart-theme';
import { DashboardNavigator } from '../../dashboard-view/dashboard-navigator';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { PortfolioMessageComponent, isReady, projectsBehind, readyNote } from './portfolio-parts';

/**
 * `portfolio.type-split` (WO-2026-12 W-1) — strategic and operational rows (or, by the setting, the internal
 * classifications): projects, RAG mix, Actions done, plan %, behind schedule. A type row sets or clears the dashboard's
 * type filter where its filter bar offers one; the numbers list their projects.
 */
@Component({
  selector: 'app-portfolio-type-split-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RagMixComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel [title]="title()" subtitle="Projects with a RAG" icon="bi bi-pie-chart">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Projects could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.rows.length === 0) {
          <p class="panel-empty">No project has a RAG.</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table dash-table--narrow">
              <caption class="visually-hidden">{{ title() }}</caption>
              <thead>
                <tr>
                  <th scope="col">{{ d.groupBy === 'classification' ? 'Classification' : 'Type' }}</th>
                  <th scope="col" class="num">Projects</th>
                  <th scope="col">RAG</th>
                  <th scope="col" class="num">Actions done / plan</th>
                  <th scope="col" class="num">Behind</th>
                </tr>
              </thead>
              <tbody>
                @for (r of d.rows; track r.key) {
                  <tr [class.is-picked]="picked(r)" (click)="pickRow(r)">
                    <th scope="row">
                      @if (filters(r)) {
                        <button type="button" class="row-btn" [attr.aria-pressed]="picked(r)"
                                [attr.title]="picked(r) ? 'Show every type' : 'Show only ' + r.label.toLowerCase() + ' projects'"
                                (click)="pickRow(r); $event.stopPropagation()">{{ r.label }}</button>
                        @if (picked(r)) { <span class="chip chip--brand ms-1">Filtered</span> }
                      } @else {
                        <button type="button" class="row-btn" (click)="openProjects(r); $event.stopPropagation()">{{ r.label }}</button>
                      }
                    </th>
                    <td class="num"><button type="button" class="fig" [attr.aria-label]="r.projects + ' ' + r.label + ' projects'"
                            (click)="openProjects(r); $event.stopPropagation()">{{ r.projects }}</button></td>
                    <td><button type="button" class="fig" [attr.aria-label]="'RAG of ' + r.label + ': ' + r.green + ' green, ' + r.amber + ' amber, ' + r.red + ' red'"
                                (click)="openProjects(r); $event.stopPropagation()">
                      <app-rag-mix [green]="r.green" [amber]="r.amber" [red]="r.red" [stacked]="true" [wrap]="true" />
                    </button></td>
                    <td class="num"><button type="button" class="fig" [class.fig--bad]="(r.gapPoints ?? 0) < 0"
                            [attr.aria-label]="'Actions done against plan, ' + r.label + ': ' + doneVsPlan(r)"
                            (click)="openCompared(r); $event.stopPropagation()">{{ doneVsPlan(r) }}</button></td>
                    <td class="num"><button type="button" class="fig" [class.fig--bad]="r.behindSchedule > 0" [class.fig--zero]="r.behindSchedule === 0"
                            [attr.aria-label]="r.behindSchedule + ' ' + r.label + ' projects behind schedule'"
                            (click)="openBehind(r); $event.stopPropagation()">{{ r.behindSchedule }}</button></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <p class="panel-foot">
            <span>Actions done / plan: over the projects with a baseline.</span>
            @if (filterOffered() && d.groupBy === 'type') { <span>Select a type to filter the dashboard.</span> }
          </p>
          @if (note(); as n) { <app-portfolio-message [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './portfolio-table.scss',
})
export class PortfolioTypeSplitWidgetComponent extends DashboardWidget<PortfolioTypeSplitData> {
  readonly key: WidgetKey = 'portfolio.type-split';
  private readonly navigator = inject(DashboardNavigator, { optional: true });
  readonly pct = pct;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  readonly title = computed(() => this.data()?.groupBy === 'classification' ? 'Projects by classification' : 'Strategic vs operational');
  readonly filterOffered = computed(() => !!this.navigator?.typeFilterOffered());

  doneVsPlan(r: PortfolioTypeSplitRow): string {
    return r.compared === 0 ? 'No baseline' : `${pct(r.actionsDone)} / ${pct(r.plan)}`;
  }

  /** A type row sets the dashboard's type filter (when its filter bar offers it). */
  filters(r: PortfolioTypeSplitRow): boolean {
    return !!r.projectType && this.filterOffered();
  }

  picked(r: PortfolioTypeSplitRow): boolean {
    return !!r.projectType && this.navigator?.projectType() === r.projectType;
  }

  pickRow(r: PortfolioTypeSplitRow): void {
    if (this.filters(r)) this.navigator!.setProjectType(this.picked(r) ? null : r.projectType!);
    else this.openProjects(r);
  }

  private projectsOf(r: PortfolioTypeSplitRow) {
    const ids = new Set(r.projectIds);
    return (this.data()?.projects ?? []).filter(p => ids.has(p.id));
  }

  openProjects(r: PortfolioTypeSplitRow): void {
    this.open(projectsBehind(`${r.label} projects`, 'Projects with a RAG, red first', this.projectsOf(r)));
  }
  openCompared(r: PortfolioTypeSplitRow): void {
    this.open(projectsBehind(`${r.label} — actions done vs plan`, 'Projects with a baseline: Actions done against the planned %',
      this.projectsOf(r).filter(p => p.plannedPercent != null)));
  }
  openBehind(r: PortfolioTypeSplitRow): void {
    this.open(projectsBehind(`${r.label} — behind schedule`, 'Forecast finish past the baseline',
      this.projectsOf(r).filter(p => p.isBehindSchedule)));
  }
}
