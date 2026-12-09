import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { formatDate } from '@angular/common';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { ProjectHistoryWeek, ProjectProgressHistoryData } from '../../../../models/project-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { ragClass } from '../../shared/rag.component';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { PortfolioMessageComponent } from '../portfolio/portfolio-parts';
import { projectSentence, projectShown, projectSubtitle } from './project-parts';

/**
 * `project.progress-history` (WO-2026-12 W-3) — Actions done week by week (AM-11: never Completion), each bar coloured by
 * that week's RAG and named with it, the planned % as a mark on each bar; the weeks recorded by the weekly snapshot
 * (F-7) and this week live. A week the snapshot did not record says so; while the record does not reach the first
 * week, "History starts <date>". A bar shows its week's values; "Show as table" lists every week. Drawn in HTML (no
 * canvas), so it prints as it shows.
 */
@Component({
  selector: 'app-project-progress-history-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Progress history" [subtitle]="subtitle()" icon="bi bi-bar-chart-steps">
      @if (shown()) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" [attr.aria-pressed]="asTable()"
                (click)="asTable.set(!asTable())">{{ asTable() ? 'Show as chart' : 'Show as table' }}</button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="The history could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!shown()) {
          <app-portfolio-message [text]="sentence()" />
        } @else {
          @if (d.historyStartsOn) {
            <p class="hist__starts"><i class="bi bi-info-circle" aria-hidden="true"></i> History starts {{ day(d.historyStartsOn) }}</p>
          }
          @if (!asTable()) {
            <div class="hist" role="group" [attr.aria-label]="'Actions done per week, ' + d.weeks + ' weeks'">
              <div class="hist__plot">
                @for (w of d.points; track w.weekEnding) {
                  <div class="hist__col">
                    @if (w.actionsDone != null) {
                      <button type="button" class="hist__bar-btn" [class.is-picked]="picked()?.weekEnding === w.weekEnding"
                              [attr.aria-label]="words(w)" [attr.aria-pressed]="picked()?.weekEnding === w.weekEnding"
                              (click)="pick(w)">
                        <span [class]="'hist__bar hist__bar--' + tone(w)" [style.height.%]="clamp(w.actionsDone)"></span>
                        @if (w.plannedPercent != null) {
                          <span class="hist__plan" [style.bottom.%]="clamp(w.plannedPercent)" aria-hidden="true"></span>
                        }
                      </button>
                    } @else {
                      <span class="hist__gap" [attr.aria-label]="words(w)" role="img"></span>
                    }
                  </div>
                }
              </div>
              <div class="hist__axis" aria-hidden="true">
                @for (w of d.points; track w.weekEnding; let i = $index) {
                  <span class="hist__tick">{{ w.live ? 'Now' : (showTick(i, d.points.length) ? short(w.weekEnding) : '') }}</span>
                }
              </div>
            </div>
            <p class="hist__legend">
              <span><span class="hist__key hist__key--bar" aria-hidden="true"></span>Actions done, coloured by the week's RAG</span>
              <span><span class="hist__key hist__key--plan" aria-hidden="true"></span>Planned %</span>
            </p>
            <p class="hist__picked" role="status">{{ picked() ? words(picked()!) : 'Choose a week to see its values.' }}</p>
          } @else {
            <div class="dash-table-wrap">
              <table class="dash-table">
                <caption class="visually-hidden">Actions done and the planned % per week</caption>
                <thead>
                  <tr><th scope="col">Week ending</th><th scope="col">Actions done</th><th scope="col">Plan</th><th scope="col">RAG</th></tr>
                </thead>
                <tbody>
                  @for (w of d.points; track w.weekEnding) {
                    <tr>
                      <th scope="row">{{ day(w.weekEnding) }}@if (w.live) { <small> (this week, live)</small> }</th>
                      @if (w.actionsDone != null) {
                        <td>{{ pct(w.actionsDone) }}</td>
                        <td>{{ w.plannedPercent != null ? pct(w.plannedPercent) : 'No baseline' }}</td>
                        <td>{{ w.rag ?? '—' }}</td>
                      } @else {
                        <td colspan="3" class="hist__missing">Not recorded</td>
                      }
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './project-widget.scss',
  styles: [`
    .hist { display: flex; flex-direction: column; gap: 4px; }
    .hist__plot {
      display: flex; align-items: stretch; gap: 3px; height: 150px; padding: 0 2px;
      border-bottom: 1px solid var(--bdh);
    }
    .hist__col { position: relative; flex: 1 1 0; min-width: 0; display: flex; }
    .hist__bar-btn {
      position: relative; flex: 1; display: flex; align-items: flex-end; padding: 0; border: 0; border-radius: 3px 3px 0 0;
      background: none; cursor: pointer;
      &:hover, &:focus-visible, &.is-picked { background: rgba(var(--ar), 0.1); }
      &:focus-visible { outline: 2px solid var(--accent); outline-offset: 1px; }
    }
    .hist__bar {
      display: block; width: 100%; min-height: 2px; border-radius: 3px 3px 0 0; background: var(--t3);
      print-color-adjust: exact; -webkit-print-color-adjust: exact;
      &--red { background: var(--rag-red-fill); }
      &--amber { background: var(--rag-amber-fill); }
      &--green { background: var(--rag-green-fill); }
    }
    .hist__plan {
      position: absolute; left: -2px; right: -2px; height: 0; border-top: 2px solid var(--t1);
      print-color-adjust: exact; -webkit-print-color-adjust: exact;
    }
    .hist__gap { flex: 1; align-self: flex-end; height: 30%; border: 1px dashed var(--bdh); border-bottom: 0; border-radius: 3px 3px 0 0; }
    .hist__axis { display: flex; gap: 3px; padding: 0 2px; }
    .hist__tick { flex: 1 1 0; min-width: 0; font-size: 10.5px; color: var(--t2); text-align: center; white-space: nowrap; overflow: visible; }
    .hist__legend { display: flex; flex-wrap: wrap; gap: 4px 14px; margin: 8px 0 0; font-size: 12px; color: var(--t2); }
    .hist__key { display: inline-block; width: 12px; margin-right: 5px; vertical-align: middle; }
    .hist__key--bar { height: 10px; border-radius: 2px; background: linear-gradient(90deg, var(--rag-green-fill), var(--rag-amber-fill), var(--rag-red-fill)); }
    .hist__key--plan { height: 0; border-top: 2px solid var(--t1); }
    .hist__picked { margin: 6px 0 0; font-size: 12.5px; color: var(--t1); }
    .hist__starts { margin: 0 0 8px; font-size: 12.5px; color: var(--t2); .bi { color: var(--accent); } }
    .hist__missing { color: var(--t2); font-style: italic; }
  `],
})
export class ProjectProgressHistoryWidgetComponent extends DashboardWidget<ProjectProgressHistoryData> {
  readonly key: WidgetKey = 'project.progress-history';
  readonly pct = pct;

  readonly shown    = computed(() => projectShown(this.data()));
  readonly sentence = computed(() => projectSentence(this.data()));
  readonly subtitle = computed(() => {
    const d = this.data();
    return projectShown(d) ? `${projectSubtitle(d)} · last ${d.weeks} weeks` : '';
  });

  readonly asTable = signal(false);
  readonly picked  = signal<ProjectHistoryWeek | null>(null);

  pick(w: ProjectHistoryWeek): void {
    this.picked.set(this.picked()?.weekEnding === w.weekEnding ? null : w);
  }

  tone(w: ProjectHistoryWeek): string {
    return ragClass(w.rag);
  }

  clamp(n: number | null | undefined): number {
    return Math.min(100, Math.max(0, n ?? 0));
  }

  /** "Week ending 6 Dec 2026: Actions done 25%, plan 47%, Red" — or the week was not recorded. */
  words(w: ProjectHistoryWeek): string {
    const when = w.live ? `This week (ending ${this.day(w.weekEnding)}, live)` : `Week ending ${this.day(w.weekEnding)}`;
    if (w.actionsDone == null) return `${when}: not recorded`;
    const plan = w.plannedPercent != null ? `plan ${pct(w.plannedPercent)}` : 'no baseline';
    return `${when}: Actions done ${pct(w.actionsDone)}, ${plan}${w.rag ? `, ${w.rag}` : ''}`;
  }

  /** A week ending (`yyyy-MM-dd`, a calendar day: read as the day it names, never moved by a time zone). */
  day(isoDay: string): string {
    return formatDate(isoDay, 'MMM d, y', 'en-US');
  }

  short(isoDay: string): string {
    return formatDate(isoDay, 'd MMM', 'en-US');
  }

  /** At most about six labels under the bars: every other one from 9 weeks, every third from 14 … */
  showTick(i: number, n: number): boolean {
    const step = Math.max(1, Math.ceil(n / 6));
    return (n - 1 - i) % step === 0;
  }
}
