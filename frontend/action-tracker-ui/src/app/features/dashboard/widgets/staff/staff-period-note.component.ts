import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';

import { StaffPerformanceData } from '../../../../models/dashboard-widget.model';
import { ActionDrill } from '../../shared/drilldown.model';
import { SCOPE_NOTE, measureDrill, noActualEndNote, notJudgedNote, periodText } from './staff-drills';

/**
 * What the staff widgets' figures cover (WO-2026-11 D-5): the period, the scope, and — when there are
 * any — the completions left out of on time and late and the done items without an actual end, each
 * with the list of them.
 */
@Component({
  selector: 'app-staff-period-note',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="sp-note">
      <p class="sp-note__period"><i class="bi bi-calendar3" aria-hidden="true"></i>{{ period() }}</p>
      <p>{{ scope }}</p>
      @if (data().notJudgedItems > 0) {
        <p class="sp-note__warn">
          <i class="bi bi-info-circle" aria-hidden="true"></i>
          <span>{{ notJudged() }}
            <button type="button" class="sp-note__show" (click)="drill.emit(notJudgedList())">Show {{ data().notJudgedItems === 1 ? 'it' : 'them' }}</button>
          </span>
        </p>
      }
      @if (data().noActualEndItems > 0) {
        <p class="sp-note__warn">
          <i class="bi bi-info-circle" aria-hidden="true"></i>
          <span>{{ noActualEnd() }}
            <button type="button" class="sp-note__show" (click)="drill.emit(noActualEndList())">Show {{ data().noActualEndItems === 1 ? 'it' : 'them' }}</button>
          </span>
        </p>
      }
    </div>
  `,
  styles: [`
    :host { display: block; }
    .sp-note { display: flex; flex-direction: column; gap: 4px; margin-top: 12px; font-size: 12px; color: var(--t2); }
    .sp-note p { display: flex; gap: 6px; margin: 0; line-height: 1.45; }
    .sp-note__period { font-weight: 600; color: var(--t1); }
    .sp-note__warn { color: var(--t1); }
    .sp-note__show {
      padding: 0 2px; border: 0; background: transparent; color: var(--accent); font: inherit; font-weight: 700;
      text-decoration: underline; text-underline-offset: 2px; cursor: pointer;
    }
  `],
})
export class StaffPeriodNoteComponent {
  readonly data  = input.required<StaffPerformanceData>();
  readonly drill = output<ActionDrill>();

  readonly scope       = SCOPE_NOTE;
  readonly period      = computed(() => periodText(this.data()));
  readonly notJudged   = computed(() => notJudgedNote(this.data()));
  readonly noActualEnd = computed(() => noActualEndNote(this.data().noActualEndItems));

  notJudgedList(): ActionDrill { return measureDrill('notJudged', this.data(), null); }
  noActualEndList(): ActionDrill { return measureDrill('noActualEnd', this.data(), null); }
}
