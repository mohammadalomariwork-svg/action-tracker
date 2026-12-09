import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { DatePipe } from '@angular/common';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { BaselineForecastRow, BaselineForecastData } from '../../../../models/department-view-widget.model';
import { barStyle } from '../../../projects/components/project-gantt/gantt-layout.util';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RagBadgeComponent } from '../../shared/rag.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { portfolioProjectsDrill, varianceWords } from '../drill-rows';
import { PortfolioMessageComponent, isReady, plural, readyNote } from '../portfolio/portfolio-parts';
import { ForecastBars, chartFrame, forecastBars, monthScale, splitTickLabel } from './department-view-parts';

interface ChartRow {
  row: BaselineForecastRow;
  bars: ForecastBars;
  /** The row in words for a screen reader (the bars are pictures). */
  words: string;
}

/** More months than this: the month band keeps its ticks but drops its labels (the quarters still name them). */
const MONTH_LABELS_UP_TO = 15;

/**
 * `portfolio.baseline-vs-forecast` (WO-2026-12 W-2) — per project over the server's months (`monthsBack` / `monthsAhead`):
 * the baseline as a grey bar, the forecast (the current planned dates) under it, the forecast's days past the baseline end
 * marked, the today line; "No baseline" in words where there is none. The most working days behind first, `topN` rows;
 * "View all N" lists every project counted. Geometry is the project Gantt's (`gantt-layout.util`): its scale, `barGeometry`,
 * `todayPosition` and `headerTicks` — positions are percentages, so the chart also prints fitted to the page.
 */
@Component({
  selector: 'app-portfolio-baseline-forecast-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DashPanelComponent, RagBadgeComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Baseline vs forecast" [subtitle]="subtitle()" icon="bi bi-bar-chart-steps">
      @if (viewAll(); as n) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openAll()">View all {{ n }}</button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="The chart could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.rows.length === 0) {
          <p class="panel-empty">No project is under way.</p>
        } @else {
          <div class="bvf" role="group" [attr.aria-label]="'Baseline and forecast, ' + (d.rangeFrom | date:'MMM y':'UTC') + ' to ' + (d.rangeTo | date:'MMM y':'UTC')">
            <div class="bvf__head" aria-hidden="true">
              <span class="bvf__corner"></span>
              <div class="bvf__scale">
                <div class="bvf__band">
                  @for (t of quarters(); track t.left) {
                    <span class="bvf__tick bvf__tick--split" [style.left.%]="t.left" [style.width.%]="t.width" [attr.title]="t.title"><span>{{ t.head }}</span><span>{{ t.tail }}</span></span>
                  }
                </div>
                <div class="bvf__band bvf__band--months">
                  @for (t of frame().ticks.bottom; track t.left) {
                    <span class="bvf__tick" [style.left.%]="t.left" [style.width.%]="t.width" [attr.title]="t.title">{{ monthLabels() ? t.label : '' }}</span>
                  }
                </div>
              </div>
            </div>
            <ul class="bvf__rows">
              @for (c of chart(); track c.row.project.id) {
                <li class="bvf__row">
                  <div class="bvf__name">
                    <button type="button" class="row-btn" (click)="openProject(c.row)">{{ c.row.project.name }}</button>
                    <small>{{ c.row.project.code }} · <app-rag-badge [rag]="c.row.project.rag" /></small>
                  </div>
                  <div class="bvf__track" aria-hidden="true">
                    @for (t of frame().ticks.bottom; track t.left) {
                      <span class="bvf__grid" [style.left.%]="t.left"></span>
                    }
                    @if (frame().today; as x) { <span class="bvf__today" [style.left.%]="x"></span> }
                    @if (!c.row.hasBaseline) {
                      <span class="bvf__none">No baseline</span>
                    } @else if (c.bars.baseline) {
                      <span class="bvf__bar bvf__bar--baseline" [style]="style(c.bars.baseline)"></span>
                    }
                    @if (c.bars.forecast) {
                      <span class="bvf__bar bvf__bar--forecast" [class.cut-start]="c.bars.forecastCutStart"
                            [class.cut-end]="c.bars.forecastCutEnd" [style]="style(c.bars.forecast)"></span>
                    }
                    @if (c.bars.past) { <span class="bvf__bar bvf__bar--past" [style]="style(c.bars.past)"></span> }
                    @if (!c.bars.forecast) { <span class="bvf__none bvf__none--right">Outside these months</span> }
                  </div>
                  <span class="visually-hidden">{{ c.words }}</span>
                </li>
              }
            </ul>
            <ul class="bvf__legend" aria-hidden="true">
              <li><span class="sw sw--baseline"></span>Baseline</li>
              <li><span class="sw sw--forecast"></span>Forecast</li>
              <li><span class="sw sw--past"></span>Past baseline</li>
              <li><span class="sw sw--today"></span>Today</li>
            </ul>
          </div>
          <p class="panel-foot">
            <span>{{ plural(d.pastBaselineCount, 'project') }} past {{ d.pastBaselineCount === 1 ? 'its' : 'their' }} baseline
              @if (d.withoutBaseline > 0) { · {{ d.withoutBaseline }} without a baseline }</span>
          </p>
          @if (note(); as n) { <app-portfolio-message class="d-block mt-2" [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrls: ['../portfolio/portfolio-table.scss', './department-view.scss'],
})
export class PortfolioBaselineForecastWidgetComponent extends DashboardWidget<BaselineForecastData> {
  readonly key: WidgetKey = 'portfolio.baseline-vs-forecast';
  readonly plural = plural;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  /** "View all N" when not every project is drawn — one element as the whole block, so it is projected into the header. */
  readonly viewAll = computed(() => {
    const d = this.data();
    return this.ready() && d && d.total > d.rows.length ? d.total : 0;
  });

  private readonly scale = computed(() => {
    const d = this.data();
    return d?.rangeFrom && d.rangeTo ? monthScale(d.rangeFrom, d.rangeTo) : null;
  });
  readonly frame = computed(() => {
    const s = this.scale();
    return s ? chartFrame(s, this.data()?.asOf) : { ticks: { top: [], bottom: [] }, today: null };
  });
  /** The quarter labels as "Q3" + "2027": the year wraps out of sight where the quarter's band is too narrow for it. */
  readonly quarters = computed(() => this.frame().ticks.top.map(t => ({ ...t, ...splitTickLabel(t.label) })));
  readonly monthLabels = computed(() => this.frame().ticks.bottom.length <= MONTH_LABELS_UP_TO);

  readonly chart = computed<ChartRow[]>(() => {
    const s = this.scale();
    const d = this.data();
    if (!s || !d) return [];
    return d.rows.map(row => ({ row, bars: forecastBars(s, row), words: this.words(row) }));
  });

  readonly subtitle = computed(() => {
    const d = this.data();
    if (!d || !isReady(d)) return 'Per project: baseline, forecast finish and the part past the baseline';
    const shown = d.rows.length < d.total ? `${d.rows.length} of ${d.total} projects` : plural(d.total, 'project');
    return `${shown}, the most behind first`;
  });

  style = barStyle;

  private words(r: BaselineForecastRow): string {
    const day = (iso: string | null | undefined) =>
      iso ? new Date(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' }) : '';
    const forecast = `forecast ${day(r.plannedStartDate)} to ${day(r.plannedEndDate)}`;
    if (!r.hasBaseline) return `No baseline; ${forecast}.`;
    const variance = varianceWords(r.project.varianceWorkingDays);
    return `Baseline ${day(r.baselineStartDate)} to ${day(r.baselineEndDate)}; ${forecast}`
      + (r.pastBaseline ? ', past the baseline' : '') + (variance ? `; ${variance}.` : '.');
  }

  /** The project target with the project, else the project page (F-8). */
  openProject(r: BaselineForecastRow): void {
    this.open({ kind: 'dashboard', target: 'project', projectId: r.project.id, departmentId: r.project.departmentKey ?? undefined });
  }

  openAll(): void {
    const d = this.data();
    if (d) this.open(portfolioProjectsDrill('Baseline vs forecast', 'Every project counted, the most behind first', d.projects));
  }
}
