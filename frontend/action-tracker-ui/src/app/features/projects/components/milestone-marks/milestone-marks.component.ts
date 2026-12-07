import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * WO-2026-12 F-1: the "Gate" and "Key" chips of a milestone (milestone list, milestone page,
 * Gantt label). Nothing is drawn for a milestone with neither flag. Text in --t1 on a light tint
 * of the mark's tone (4.5:1 in both themes); the icon carries the tone: gate = --accent diamond,
 * key = --warn star (the Gantt's diamond and the form's switches use the same tones).
 */
@Component({
  selector: 'app-milestone-marks',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (isGate()) {
      <span class="mm-chip mm-chip--gate" title="Gate"><i class="bi bi-diamond-fill" aria-hidden="true"></i>Gate</span>
    }
    @if (isKeyMilestone()) {
      <span class="mm-chip mm-chip--key" title="Key milestone"><i class="bi bi-star-fill" aria-hidden="true"></i>Key<span class="visually-hidden"> milestone</span></span>
    }
  `,
  styles: [`
    :host { display: inline-flex; flex-wrap: wrap; gap: 0.25rem; vertical-align: middle; }
    :host:empty { display: none; }
    .mm-chip {
      display: inline-flex;
      align-items: center;
      gap: 0.25rem;
      padding: 0.05rem 0.45rem;
      border-radius: 999px;
      font-size: 0.7rem;
      font-weight: 600;
      line-height: 1.4;
      white-space: nowrap;
      color: var(--t1);
      i { font-size: 0.62rem; }
    }
    .mm-chip--gate {
      background: rgba(var(--ar), 0.12);
      border: 1px solid rgba(var(--ar), 0.45);
      i { color: var(--accent); }
    }
    .mm-chip--key {
      background: rgba(var(--warnr), 0.12);
      border: 1px solid rgba(var(--warnr), 0.5);
      i { color: var(--warn); }
    }
    @media print {
      .mm-chip { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
    }
  `],
})
export class MilestoneMarksComponent {
  readonly isGate = input(false);
  readonly isKeyMilestone = input(false);
}
