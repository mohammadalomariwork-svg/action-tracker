import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { formatDate } from '@angular/common';

import { ActionSource } from '../../../../core/models/action-item.model';
import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { OfficeActionSourceBar, OfficeActionsBySourceData } from '../../../../models/office-tracker-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { PortfolioMessageComponent, isReady, officeActionsDrill, plural, readyNote } from '../portfolio/portfolio-parts';
import { OFFICE_CREATORS_NOTE } from './office-tracker-parts';

/**
 * `office.actions-by-source` (WO-2026-12 W-4) — the office actions by where they came from (F-5): Meeting, E-mail, Manual,
 * Project milestone, always all four. The `count` setting: the open ones, or every one created in the last `periodDays`
 * days. A bar lists its items (the list's `source`, with `openOnly` or the `created` measure).
 */
@Component({
  selector: 'app-office-actions-by-source-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Office actions by source" [subtitle]="subtitle()" icon="bi bi-diagram-2">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Office actions could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else {
          <ul class="list-unstyled m-0">
            @for (bar of d.bars; track bar.sourceCode) {
              <li>
                <button type="button" class="src-bar" [attr.aria-label]="bar.count + ' ' + what(d) + ' from ' + bar.label"
                        (click)="openBar(bar)">
                  <span class="src-bar__label">{{ bar.label }}</span>
                  <span class="src-bar__track" aria-hidden="true">
                    <span class="src-bar__fill" [style.width.%]="share(bar)"></span>
                  </span>
                  <span class="src-bar__n">{{ bar.count }}</span>
                </button>
              </li>
            }
          </ul>
          <p class="panel-foot">
            <span>{{ total(d) }}</span>
            <span>{{ creators }}</span>
          </p>
          @if (note(); as n) { <app-portfolio-message class="d-block mt-2" [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrls: ['../portfolio/portfolio-table.scss', './office-tracker.scss'],
})
export class OfficeActionsBySourceWidgetComponent extends DashboardWidget<OfficeActionsBySourceData> {
  readonly key: WidgetKey = 'office.actions-by-source';
  readonly creators = OFFICE_CREATORS_NOTE;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  private readonly max = computed(() => Math.max(1, ...(this.data()?.bars ?? []).map(b => b.count)));

  readonly subtitle = computed(() => {
    const d = this.data();
    if (!d || d.count === 'open') return 'Open office actions, by where they came from';
    return `Office actions created since ${formatDate(d.periodStart, 'MMM d, y', 'en-US', 'UTC')} (the last ${d.periodDays} days)`;
  });

  /** "open office actions" / "office actions created in the period" — the bars' unit. */
  what(d: OfficeActionsBySourceData): string {
    return d.count === 'open' ? 'open office actions' : 'office actions created in the period';
  }

  total(d: OfficeActionsBySourceData): string {
    return d.count === 'open' ? plural(d.total, 'open action') : `${plural(d.total, 'action')} created in the period`;
  }

  share(bar: OfficeActionSourceBar): number {
    return (bar.count / this.max()) * 100;
  }

  openBar(bar: OfficeActionSourceBar): void {
    const d = this.data();
    if (!d) return;
    const source = bar.sourceCode as ActionSource;
    if (d.count === 'open') {
      this.open(officeActionsDrill(d, `Office actions from ${bar.label} — open`, 'Created by the office, open',
        { source, openOnly: true }));
    } else {
      this.open(officeActionsDrill(d, `Office actions from ${bar.label} — created in the period`,
        `Created by the office in the last ${d.periodDays} days`, { source }, null, 'created'));
    }
  }
}
