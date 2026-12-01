import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import {
  ADDED_AFTER_APPROVAL, baselineVarianceLabel, baselineVarianceTone,
} from '../../utils/schedule-baseline.util';

/**
 * `<app-baseline-variance [days] [addedAfterBaseline]>` (WO-2026-11 P-4b, AM-6 rule 7) — a
 * pill comparing a date with the approved baseline: "5 days late", "On the baseline",
 * "2 days early", or "Added after approval" for a record created after the baseline
 * (it has no baseline, so no variance). Nothing without a baseline (Draft). Calendar days.
 */
@Component({
  selector: 'app-baseline-variance',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (addedAfterBaseline()) {
      <span class="bv bv--added" [attr.title]="'This record was created after the project\\'s baseline, so it has no baseline to compare with.'">
        <i class="bi bi-plus-circle" aria-hidden="true"></i> {{ added }}
      </span>
    } @else if (label(); as l) {
      <span class="bv" [class.bv--late]="tone() === 'late'" [class.bv--ok]="tone() === 'ok'">
        @if (prefix()) { <span class="bv__prefix">{{ prefix() }}</span> }{{ l }}<span class="visually-hidden"> against the baseline</span>
      </span>
    }
  `,
  styles: [`
    :host { display: inline; }
    .bv {
      display: inline-flex; align-items: center; gap: 0.25rem;
      margin-left: 0.35rem; padding: 0 0.4rem; border-radius: var(--r-sm, 0.25rem);
      font-size: 11px; font-weight: 700; line-height: 1.6; color: var(--t1);
      background: rgba(var(--infor), 0.14); white-space: nowrap;
    }
    .bv--late { background: rgba(var(--errr), 0.16); }
    .bv--ok   { background: rgba(var(--okr), 0.16); }
    .bv--added { background: rgba(var(--infor), 0.16); }
    .bv__prefix { font-weight: 600; color: var(--t2); }
  `],
})
export class BaselineVarianceComponent {
  readonly days = input<number | null | undefined>(null);
  readonly addedAfterBaseline = input<boolean | null | undefined>(false);
  /** Optional text before the value, e.g. "Planned: ". */
  readonly prefix = input<string>('');

  readonly added = ADDED_AFTER_APPROVAL;
  readonly label = computed(() => baselineVarianceLabel(this.days()));
  readonly tone = computed(() => baselineVarianceTone(this.days()));
}
