import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { formatDate } from '@angular/common';

import { StaffMeasure, WidgetKey } from '../../../../models/dashboard-widget.model';
import { OfficeActionWeekRow, OfficeActionsClosedPerWeekData } from '../../../../models/office-tracker-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { PortfolioMessageComponent, isReady, officeActionsDrill, readyNote } from '../portfolio/portfolio-parts';
import { OFFICE_CREATORS_NOTE, day } from './office-tracker-parts';

type Kind = 'onTime' | 'late' | 'notJudged';

const KIND_WORDS: Readonly<Record<Kind, string>> = { onTime: 'on time', late: 'late', notJudged: 'not judged' };

/**
 * `office.actions-closed-per-week` (WO-2026-12 W-4) — the office actions closed in each of the last `weeks` weeks
 * (Monday to Sunday, by the week of the actual end), stacked on time / late by the D-5 rules; closures before actual
 * dates were recorded reliably are named "not judged". Each figure lists that week's items (`actualEndFrom` /
 * `actualEndTo` with the D-5 measure).
 */
@Component({
  selector: 'app-office-actions-closed-per-week-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Office actions closed per week" [subtitle]="subtitle()" icon="bi bi-bar-chart-steps">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Office actions could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else {
          <p class="cpw-legend" aria-hidden="true">
            <span><i class="cpw-key cpw-key--on"></i>On time</span>
            <span><i class="cpw-key cpw-key--late"></i>Late</span>
            @if (d.notJudged > 0) { <span><i class="cpw-key cpw-key--nj"></i>Not judged</span> }
          </p>
          <ul class="cpw">
            @for (w of d.rows; track w.weekStart) {
              <li class="cpw__row" [class.cpw__row--now]="w.isCurrent">
                <span class="cpw__week">{{ weekLabel(w) }}</span>
                <span class="cpw__bar" aria-hidden="true">
                  @if (w.onTime > 0) { <span class="cpw__seg cpw__seg--on" [style.width.%]="share(w.onTime)"></span> }
                  @if (w.late > 0) { <span class="cpw__seg cpw__seg--late" [style.width.%]="share(w.late)"></span> }
                  @if (w.notJudged > 0) { <span class="cpw__seg cpw__seg--nj" [style.width.%]="share(w.notJudged)"></span> }
                </span>
                <span class="cpw__figs">
                  <button type="button" class="fig" [class.fig--zero]="w.onTime === 0"
                          [attr.aria-label]="w.onTime + ' closed on time, ' + weekWords(w)"
                          (click)="openWeek(w, 'onTime')">{{ w.onTime }}</button>
                  <span class="cpw__sep" aria-hidden="true">/</span>
                  <button type="button" class="fig" [class.fig--bad]="w.late > 0" [class.fig--zero]="w.late === 0"
                          [attr.aria-label]="w.late + ' closed late, ' + weekWords(w)"
                          (click)="openWeek(w, 'late')">{{ w.late }}</button>
                  @if (w.notJudged > 0) {
                    <span class="cpw__sep" aria-hidden="true">+</span>
                    <button type="button" class="fig fig--zero"
                            [attr.aria-label]="w.notJudged + ' closed, not judged, ' + weekWords(w)"
                            (click)="openWeek(w, 'notJudged')">{{ w.notJudged }}</button>
                  }
                </span>
              </li>
            }
          </ul>
          <p class="panel-foot">
            <span>{{ d.onTime }} on time · {{ d.late }} late@if (d.notJudged > 0) { · {{ d.notJudged }} not judged }</span>
            <span>{{ footNote(d) }}</span>
          </p>
          @if (note(); as n) { <app-portfolio-message class="d-block mt-2" [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrls: ['../portfolio/portfolio-table.scss', './office-tracker.scss'],
})
export class OfficeActionsClosedPerWeekWidgetComponent extends DashboardWidget<OfficeActionsClosedPerWeekData> {
  readonly key: WidgetKey = 'office.actions-closed-per-week';

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  readonly subtitle = computed(() => `The last ${this.data()?.weeks ?? this.setting('weeks')} weeks, by the week of the actual end`);
  /** The busiest week's closures — the full bar. */
  private readonly max = computed(() =>
    Math.max(1, ...(this.data()?.rows ?? []).map(w => w.onTime + w.late + w.notJudged)));

  share(n: number): number {
    return (n / this.max()) * 100;
  }

  weekLabel(w: OfficeActionWeekRow): string {
    return w.isCurrent ? 'This week' : `${formatDate(w.weekStart, 'MMM d', 'en-US', 'UTC')}`;
  }

  /** "the week of Dec 1 to Dec 7, 2026" — a figure's full name. */
  weekWords(w: OfficeActionWeekRow): string {
    return `the week of ${formatDate(w.weekStart, 'MMM d', 'en-US', 'UTC')} to ${formatDate(w.weekEnd, 'MMM d, y', 'en-US', 'UTC')}`;
  }

  footNote(d: OfficeActionsClosedPerWeekData): string {
    const judged = d.judgedFrom
      ? ` Closures before ${formatDate(d.judgedFrom, 'MMM d, y', 'en-US', 'UTC')} are counted, not judged.`
      : '';
    return `On time: closed on or before the planned end day; actions without an owner are not counted.${judged} ${OFFICE_CREATORS_NOTE}`;
  }

  /** That week's closures of one kind: the actual end in the week, with the D-5 measure. */
  openWeek(w: OfficeActionWeekRow, kind: Kind): void {
    const d = this.data();
    if (!d) return;
    const measure: StaffMeasure = kind;
    this.open(officeActionsDrill(d,
      `Office actions closed ${KIND_WORDS[kind]}, ${this.weekWords(w)}`,
      'Created by the office; actual end in the week',
      { actualEndFrom: day(w.weekStart), actualEndTo: day(w.weekEnd) }, null, measure));
  }
}
