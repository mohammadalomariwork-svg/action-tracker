import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { formatDate } from '@angular/common';

import { ItemsMeasure, WidgetKey } from '../../../../models/dashboard-widget.model';
import { OfficeActionsStatsData, OfficeStatsTile } from '../../../../models/office-tracker-widget.model';
import { DashStatComponent } from '../../shared/dash-stat.component';
import { ActionDrill } from '../../shared/drilldown.model';
import { pct } from '../../shared/chart-theme';
import { DashboardWidget } from '../dashboard-widget';
import { settingChoices } from '../widget-catalog';
import { PortfolioMessageComponent, isReady, officeActionsDrill, plural, readyNote } from '../portfolio/portfolio-parts';
import { OFFICE_CREATORS_NOTE, STATS_TILES } from './office-tracker-parts';

/**
 * `office.actions-stats` (WO-2026-12 W-4) — the office actions' tiles, chosen and ordered in the `tiles` setting: open;
 * overdue (% of open); due this week; on-time closure against `onTimeTarget`; average days to close against
 * `daysTarget` (both over the last `periodDays` days, the F-5 / D-5 rules); extension requests pending. Each tile lists
 * its items through the widget's route — the extension tile the items with a pending request for a later planned end.
 */
@Component({
  selector: 'app-office-actions-stats-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashStatComponent, PortfolioMessageComponent],
  template: `
    @if (data(); as d) {
      @if (!ready()) {
        <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
      } @else {
        @if (note(); as n) { <app-portfolio-message class="pf-note" [text]="n" [note]="true" /> }
        <div class="dash-stats dash-stats--wide">
          @for (tile of d.tiles; track tile) {
            @switch (tile) {
              @case ('open') {
                <app-dash-stat icon="bi bi-inbox" label="Open" [value]="figure(d.open)"
                               detail="Office actions still to do"
                               hint="Show the office's open actions" (activate)="openTile('open')" />
              }
              @case ('overdue') {
                <app-dash-stat icon="bi bi-alarm" label="Overdue" [value]="figure(d.overdue)"
                               [tone]="d.overdue > 0 ? 'danger' : 'brand'"
                               [detail]="d.overduePercent == null ? 'No open action' : pct(d.overduePercent) + ' of open'"
                               hint="Show the office's overdue actions" (activate)="openTile('overdue')" />
              }
              @case ('dueThisWeek') {
                <app-dash-stat icon="bi bi-calendar-week" label="Due this week" [value]="figure(d.dueThisWeek)"
                               detail="Open, planned end in the next 7 days"
                               hint="Show the office's actions due in the next 7 days" (activate)="openTile('dueThisWeek')" />
              }
              @case ('onTime') {
                <app-dash-stat icon="bi bi-check2-circle" label="On-time closure" [value]="pct(d.onTimePercent)"
                               [tone]="d.onTimeMeetsTarget === false ? 'danger' : 'brand'"
                               [detail]="onTimeDetail(d)"
                               hint="Show the actions closed on time in the period" (activate)="openTile('onTime')" />
              }
              @case ('daysToClose') {
                <app-dash-stat icon="bi bi-stopwatch" label="Average days to close" [value]="daysValue(d)"
                               [tone]="d.daysMeetsTarget === false ? 'danger' : 'brand'"
                               [detail]="daysDetail(d)"
                               hint="Show the closures the average is taken over" (activate)="openTile('daysToClose')" />
              }
              @case ('extensions') {
                <app-dash-stat icon="bi bi-calendar-plus" label="Extension requests" [value]="figure(d.extensionRequests)"
                               detail="Pending requests for a later planned end"
                               hint="Show the actions with a pending extension request" (activate)="openTile('extensions')" />
              }
            }
          }
        </div>
        <p class="os-foot">{{ periodNote(d) }} {{ creators }}</p>
      }
    } @else {
      <div class="dash-stats dash-stats--wide">
        @for (tile of chosen(); track tile) {
          <app-dash-stat [icon]="iconOf(tile)" [label]="labelOf(tile)" [value]="figure(null)" [loading]="loading()" />
        }
      </div>
    }
  `,
  styleUrl: '../styles/stat-widget.scss',
  styles: [`
    .pf-note { margin-bottom: 10px; }
    .dash-stats--wide { grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); }
    .os-foot { margin: 8px 2px 0; font-size: 12px; color: var(--t2); }
  `],
})
export class OfficeActionsStatsWidgetComponent extends DashboardWidget<OfficeActionsStatsData> {
  readonly key: WidgetKey = 'office.actions-stats';
  readonly pct = pct;
  readonly creators = OFFICE_CREATORS_NOTE;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  /** The tiles chosen (before the data comes: the skeletons). */
  readonly chosen = computed(() => settingChoices(this.key, this.settings(), 'tiles') as OfficeStatsTile[]);

  labelOf(tile: OfficeStatsTile): string {
    return STATS_TILES[tile]?.[0] ?? tile;
  }
  iconOf(tile: OfficeStatsTile): string {
    return STATS_TILES[tile]?.[1] ?? 'bi bi-grid';
  }

  onTimeDetail(d: OfficeActionsStatsData): string {
    const judged = d.closedOnTime + d.closedLate;
    if (judged === 0) return `None judged in the period · target ${d.onTimeTarget}%`;
    const verdict = d.onTimeMeetsTarget ? 'target met' : 'below target';
    return `${d.closedOnTime} of ${judged} on time · target ${d.onTimeTarget}%, ${verdict}`;
  }

  daysValue(d: OfficeActionsStatsData): string | number {
    if (this.failed()) return '—';
    return d.averageDaysToClose == null ? '—' : d.averageDaysToClose;
  }

  daysDetail(d: OfficeActionsStatsData): string {
    if (d.daysToCloseCount === 0) return `None closed in the period · target ${d.daysTarget} days`;
    const verdict = d.daysMeetsTarget ? 'target met' : 'above target';
    return `${plural(d.daysToCloseCount, 'closure')} · target ${d.daysTarget} days, ${verdict}`;
  }

  /**
   * The period of on-time closure and days to close; closures before the day actual dates became reliable are counted,
   * not judged (D-5) — said when that day lies inside the period.
   */
  periodNote(d: OfficeActionsStatsData): string {
    const from = formatDate(d.periodStart, 'MMM d, y', 'en-US', 'UTC');
    const base = `On-time closure and days to close: closed since ${from} (the last ${d.periodDays} days)`;
    if (!d.judgedFrom || d.judgedFrom.slice(0, 10) <= d.periodStart.slice(0, 10)) return `${base}.`;
    return `${base}; closures before ${formatDate(d.judgedFrom, 'MMM d, y', 'en-US', 'UTC')} are counted, not judged.`;
  }

  openTile(tile: OfficeStatsTile): void {
    const d = this.data();
    if (!d) return;
    const days = `the last ${d.periodDays} days`;
    const [title, subtitle, filter, measure]: [string, string, ActionDrill['filter'], ItemsMeasure?] =
      tile === 'open'          ? ['Office actions — open', 'Created by the office, open', { openOnly: true }]
      : tile === 'overdue'     ? ['Office actions — overdue', 'Created by the office, open and overdue', { overdueOnly: true }]
      : tile === 'dueThisWeek' ? ['Office actions — due this week', 'Created by the office, open, planned end in the next 7 days', { dueBucket: 'next7' }]
      : tile === 'onTime'      ? ['Office actions — closed on time', `${this.onTimeDetail(d)} · ${days}`, {}, 'onTime']
      : tile === 'daysToClose' ? ['Office actions — days to close', `Closed in ${days}; average ${d.averageDaysToClose ?? '—'} days`, {}, 'daysToClose']
      : ['Office actions — extension requests', 'Created by the office, with a pending request for a later planned end', {}, 'extensionRequest'];
    this.open(officeActionsDrill(d, title, subtitle, filter, null, measure));
  }
}
