import { ChangeDetectionStrategy, Component, computed } from '@angular/core';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { OfficeActionOwnerRow, OfficeActionsByOwnerData } from '../../../../models/office-tracker-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { PortfolioMessageComponent, isReady, officeActionsDrill, plural, readyNote } from '../portfolio/portfolio-parts';
import { OFFICE_CREATORS_NOTE } from './office-tracker-parts';

/**
 * `office.actions-by-owner` (WO-2026-12 W-4) — the owners with the most open office actions (`topN`, default 6): their
 * department (the one holding most of their open office actions, "+N" more), open, overdue and a load bar against the
 * busiest owner. A shared action counts for each of its owners — the foot says so. Each figure lists the owner's items.
 */
@Component({
  selector: 'app-office-actions-by-owner-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Office actions by owner" [subtitle]="subtitle()" icon="bi bi-people">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Office actions could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.owners.length === 0) {
          <p class="panel-empty">{{ d.openActions === 0 ? 'The office has no open action.' : 'No open office action has an owner.' }}</p>
        } @else {
          <ul class="obo">
            @for (o of d.owners; track o.userId) {
              <li class="obo__row">
                <div class="obo__who">
                  <button type="button" class="row-btn" (click)="openOwner(o, false)"
                          [attr.aria-label]="o.name + ': ' + o.open + ' open office actions'">{{ o.name }}</button>
                  <small>{{ department(o) }}</small>
                </div>
                <span class="obo__track" aria-hidden="true">
                  <span class="obo__fill" [style.width.%]="share(o, d)"></span>
                </span>
                <span class="obo__figs">
                  <button type="button" class="fig" [class.fig--zero]="o.open === 0"
                          [attr.aria-label]="o.open + ' open office actions of ' + o.name"
                          (click)="openOwner(o, false)">{{ o.open }}</button>
                  <span class="obo__unit">open</span>
                  <button type="button" class="fig" [class.fig--bad]="o.overdue > 0" [class.fig--zero]="o.overdue === 0"
                          [attr.aria-label]="o.overdue + ' overdue office actions of ' + o.name"
                          (click)="openOwner(o, true)">{{ o.overdue }}</button>
                  <span class="obo__unit">overdue</span>
                </span>
              </li>
            }
          </ul>
          <p class="panel-foot obo__foot">
            <span>{{ countText(d) }}</span>
            <span>A shared action counts for each of its owners. {{ creators }}</span>
          </p>
          @if (note(); as n) { <app-portfolio-message class="d-block mt-2" [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrls: ['../portfolio/portfolio-table.scss', './office-tracker.scss'],
})
export class OfficeActionsByOwnerWidgetComponent extends DashboardWidget<OfficeActionsByOwnerData> {
  readonly key: WidgetKey = 'office.actions-by-owner';
  readonly creators = OFFICE_CREATORS_NOTE;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  readonly subtitle = computed(() => 'Most open first · created by the office');

  department(o: OfficeActionOwnerRow): string {
    const name = o.departmentName || 'No department';
    return o.otherDepartments > 0 ? `${name} +${o.otherDepartments}` : name;
  }

  /** The load bar: open against the busiest owner's open. */
  share(o: OfficeActionOwnerRow, d: OfficeActionsByOwnerData): number {
    return d.maxOpen > 0 ? (o.open / d.maxOpen) * 100 : 0;
  }

  countText(d: OfficeActionsByOwnerData): string {
    const owners = d.ownerCount > d.owners.length
      ? `Top ${d.owners.length} of ${d.ownerCount} owners`
      : plural(d.ownerCount, 'owner');
    return `${owners} · ${plural(d.openActions, 'open action')}`;
  }

  /** The owner's open (or open and overdue) office actions — the list's `assigneeId`. */
  openOwner(o: OfficeActionOwnerRow, overdue: boolean): void {
    const d = this.data();
    if (!d) return;
    this.open(officeActionsDrill(d,
      `${o.name} — ${overdue ? 'overdue' : 'open'} office actions`,
      overdue ? 'Created by the office, open and overdue' : 'Created by the office, open',
      { assigneeId: o.userId, ...(overdue ? { overdueOnly: true } : { openOnly: true }) }));
  }
}
