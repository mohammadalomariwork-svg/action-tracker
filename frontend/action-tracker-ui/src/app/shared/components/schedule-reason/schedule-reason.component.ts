import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SCHEDULE_REASON_MAX, scheduleReasonProblem } from '../../utils/schedule-baseline.util';

/**
 * `<app-schedule-reason>` (WO-2026-11 P-4b, AM-6 rule 6) — the reason kept with a change of
 * planned dates made after the project's baseline. Shown by the edit forms only when the
 * record's project has a baseline and a planned date changes. Optional, except when a
 * project's planned end moves later (D3 — `required`). The server applies the same rule.
 */
@Component({
  selector: 'app-schedule-reason',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule],
  template: `
    <div class="sr">
      <label class="form-label sr__label" [for]="inputId()">
        Reason for the schedule change
        @if (required()) {
          <span class="text-danger" aria-hidden="true">*</span>
        } @else {
          <span class="sr__optional">(optional)</span>
        }
      </label>
      <textarea class="form-control" rows="2" [id]="inputId()" [attr.maxlength]="max"
                [ngModel]="reason()" (ngModelChange)="reason.set($event)"
                [attr.aria-required]="required()"
                [attr.aria-invalid]="!!problem()"
                [attr.aria-describedby]="describedBy()"></textarea>
      <p class="sr__note" [id]="inputId() + '-note'">
        <i class="bi bi-clock-history" aria-hidden="true"></i>
        The approved baseline stays as it is; this change is listed under Schedule changes on the project page{{ required() ? ' and sent to the project\\'s managers and sponsors' : '' }}.
      </p>
      @if (problem(); as p) {
        <p class="sr__error" role="alert" [id]="inputId() + '-error'">{{ p }}</p>
      }
    </div>
  `,
  styles: [`
    .sr { margin-bottom: 0.75rem; }
    .sr__label { display: flex; gap: 0.35rem; align-items: baseline; }
    .sr__optional { font-weight: 400; color: var(--t2); font-size: 0.8125rem; }
    .sr__note { margin: 0.25rem 0 0; font-size: 0.8125rem; color: var(--t2); }
    .sr__error {
      margin: 0.35rem 0 0; padding: 0.35rem 0.5rem; border-radius: var(--r-sm, 0.25rem);
      font-size: 0.8125rem; color: var(--t1); background: rgba(var(--errr), 0.14);
      border-left: 3px solid var(--err);
    }
  `],
})
export class ScheduleReasonComponent {
  readonly inputId = input.required<string>();
  /** D3: the project's planned end moves later. */
  readonly required = input(false);
  /** Show the "required" message (after a save attempt); a too-long text is shown at once. */
  readonly showErrors = input(false);
  readonly reason = model<string>('');
  readonly max = SCHEDULE_REASON_MAX;

  readonly problem = computed(() => {
    const p = scheduleReasonProblem(this.reason(), this.required());
    if (!p) return null;
    return this.showErrors() || (this.reason() ?? '').trim().length > SCHEDULE_REASON_MAX ? p : null;
  });

  readonly describedBy = computed(() =>
    this.inputId() + '-note' + (this.problem() ? ' ' + this.inputId() + '-error' : ''));
}
