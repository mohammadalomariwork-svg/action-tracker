import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { RoadmapLoadCell, RoadmapLoadData, RoadmapLoadMonth, RoadmapLoadRow } from '../../../../models/roadmap-widget.model';
import { PortfolioMilestoneRef } from '../../../../models/portfolio-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { portfolioMilestonesDrill } from '../drill-rows';
import { PortfolioMessageComponent, isReady, plural, readyNote } from '../portfolio/portfolio-parts';
import { monthName } from './roadmap-parts';
import { RoadmapScenarioBannerComponent } from './roadmap-scenario-banner.component';
import { RoadmapScenarioStore } from './roadmap-scenario.store';

/**
 * `roadmap.load-by-month` (WO-2026-12 W-5) — the gates and key milestones (every milestone with `allMilestones`) due per
 * department and month, this month and the five after it, against the load threshold (`threshold`; 0 = the system's
 * `Portfolio:MilestoneLoadThreshold`). A cell above it is a peak: marked by colour **and** the word "Peak"; a month holding
 * a peak is marked in the total row. Every figure is a button listing exactly its milestones (the cell's ids).
 *
 * WO-2026-12 W-7: while the roadmap's scenario is on, the figures are the scenario's (the page passes its answer), under
 * the banner "Scenario — not saved. Live plans are unchanged."
 */
@Component({
  selector: 'app-roadmap-load-by-month-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent, RoadmapScenarioBannerComponent],
  template: `
    <app-dash-panel title="Milestone load by month" [subtitle]="subtitle()" icon="bi bi-calendar3">
      @if (scenarioOn()) {
        <app-roadmap-scenario-banner />
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="The load could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.rows.length === 0) {
          <p class="panel-empty">No project is under way.</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table dash-table--narrow rl">
              <caption class="visually-hidden">{{ what() }} due per department and month; a peak is above {{ d.threshold }}</caption>
              <thead>
                <tr>
                  <th scope="col">{{ d.hasDepartments ? 'Department' : 'Office' }}</th>
                  @for (m of d.months; track m.month) {
                    <th scope="col" class="num">{{ monthHead(m.month).month }} <span class="rl__year">{{ monthHead(m.month).year }}</span></th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (r of d.rows; track r.key ?? r.name) {
                  <tr>
                    <th scope="row">{{ r.name }}</th>
                    @for (c of r.cells; track c.month) {
                      <td class="num" [class.is-peak]="c.isOver">
                        <button type="button" class="fig" [class.fig--zero]="c.count === 0" [attr.aria-label]="cellWords(r, c)"
                                (click)="openCell(r, c)">{{ c.count }}</button>
                        @if (c.isOver) { <span class="rl__peak" aria-hidden="true">Peak</span> }
                      </td>
                    }
                  </tr>
                }
                <tr class="total">
                  <th scope="row">Total</th>
                  @for (m of d.months; track m.month) {
                    <td class="num" [class.is-peak]="m.isOver">
                      <button type="button" class="fig" [class.fig--zero]="m.total === 0" [attr.aria-label]="monthWords(m)"
                              (click)="openMonth(m)">{{ m.total }}</button>
                      @if (m.isOver) { <span class="rl__peak" aria-hidden="true">Peak</span> }
                    </td>
                  }
                </tr>
              </tbody>
            </table>
          </div>
          <p class="panel-foot">
            <span>{{ plural(d.total, unit(), unitMany()) }} in six months · threshold {{ d.threshold }}{{ d.usesSystemThreshold ? ' (the system’s)' : '' }}
              @if (peaks(); as p) { · peaks in {{ p }} }</span>
          </p>
          @if (note(); as n) { <app-portfolio-message class="d-block mt-2" [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrls: ['../portfolio/portfolio-table.scss', './roadmap.scss'],
})
export class RoadmapLoadByMonthWidgetComponent extends DashboardWidget<RoadmapLoadData> {
  readonly key: WidgetKey = 'roadmap.load-by-month';

  /** WO-2026-12 W-7: the roadmap's scenario is on — this widget shows its answer, under the banner (never in the builder's preview). */
  private readonly scenario = inject(RoadmapScenarioStore, { optional: true });
  readonly scenarioOn = computed(() => !!this.scenario?.active());
  readonly plural = plural;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));

  /** "gates and key milestones", or "milestones" with `allMilestones`. */
  readonly what = computed(() => this.data()?.allMilestones ? 'Milestones' : 'Gates and key milestones');
  readonly unit = computed(() => this.data()?.allMilestones ? 'milestone' : 'gate or key milestone');

  readonly peaks = computed(() => (this.data()?.months ?? []).filter(m => m.isOver).map(m => monthName(m.month)).join(', '));

  readonly subtitle = computed(() => {
    const d = this.data();
    if (!d || !isReady(d)) return 'Gates and key milestones due per department and month';
    return `${this.what()} due per ${d.hasDepartments ? 'department' : 'office'} and month, ${monthName(d.rangeFrom)} – ${monthName(d.rangeTo)}`;
  });

  cellWords(r: RoadmapLoadRow, c: RoadmapLoadCell): string {
    return `${plural(c.count, this.unit(), this.unitMany())}, ${r.name}, ${monthName(c.month)}${c.isOver ? ', a peak' : ''}`;
  }

  monthWords(m: RoadmapLoadMonth): string {
    return `${plural(m.total, this.unit(), this.unitMany())} in all, ${monthName(m.month)}${m.isOver ? ', a peak month' : ''}`;
  }

  openCell(r: RoadmapLoadRow, c: RoadmapLoadCell): void {
    this.open(portfolioMilestonesDrill(`${r.name}, ${monthName(c.month)}`, this.drillSubtitle(c.count, c.isOver), this.milestones(c.milestoneIds)));
  }

  openMonth(m: RoadmapLoadMonth): void {
    this.open(portfolioMilestonesDrill(monthName(m.month), this.drillSubtitle(m.total, m.isOver), this.milestones(m.milestoneIds)));
  }

  /** "Dec" over "2026" (the month's first day, as the server sends it — no time zone involved). */
  monthHead(iso: string): { month: string; year: string } {
    const [month, year] = monthName(iso).split(' ');
    return { month, year };
  }

  unitMany(): string {
    return this.data()?.allMilestones ? 'milestones' : 'gates and key milestones';
  }

  private drillSubtitle(count: number, peak: boolean): string {
    const d = this.data();
    return `${plural(count, this.unit(), this.unitMany())} due${peak && d ? `, above the threshold of ${d.threshold}` : ''}`;
  }

  /** The cell's own milestones, in the server's order (planned due day). */
  private milestones(ids: readonly string[]): PortfolioMilestoneRef[] {
    const wanted = new Set(ids);
    return (this.data()?.milestones ?? []).filter(m => wanted.has(m.id));
  }
}
