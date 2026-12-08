import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { ActionSource } from '../../../core/models/action-item.model';
import {
  ACTION_SOURCE_OPTIONS, SOURCE_REFERENCE_MAX, actionSourceProblem, cleanSourceReference,
} from '../../utils/action-source.util';

/**
 * Source, reference and source date of an action item (WO-2026-12 F-5). A Bootstrap row:
 * the source choice, the reference ("MoM 03-Nov", ≤ 200 characters) and the day of the
 * meeting or e-mail.
 *
 *  - The source date is a recorded fact: never frozen, no approval, no working-day hint;
 *    not after today (workspace calendar's time zone).
 *  - Shows the first rule a value breaks (`action-source.util.ts`); the host repeats that
 *    check before saving (`actionSourceProblem`) and sends `actionSourceCreate` /
 *    `actionSourcePatch`. The server decides.
 *
 * ```html
 * <app-action-source-fields idPrefix="al-source" [(source)]="form.source" [(reference)]="form.sourceReference"
 *                           [(date)]="form.sourceDate" [today]="today()" />
 * ```
 * Control ids are `{idPrefix}-type`, `{idPrefix}-reference`, `{idPrefix}-date`.
 */
@Component({
  selector: 'app-action-source-fields',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <fieldset class="row g-2 mb-3 asf" [disabled]="disabled()">
      <legend class="visually-hidden">Source</legend>
      <div class="col-12 col-sm-4">
        <label class="form-label" [for]="idPrefix() + '-type'">Source</label>
        <select [id]="idPrefix() + '-type'" class="form-select"
                [value]="source()" (change)="source.set(numberOf($event))">
          @for (o of options; track o.value) {
            <option [value]="o.value" [selected]="o.value === source()">{{ o.label }}</option>
          }
        </select>
      </div>
      <div class="col-12 col-sm-5">
        <label class="form-label" [for]="idPrefix() + '-reference'">Source reference</label>
        <input [id]="idPrefix() + '-reference'" type="text" class="form-control"
               [value]="reference()" (input)="reference.set(valueOf($event))"
               [attr.maxlength]="max" placeholder="e.g. MoM 03-Nov"
               [attr.aria-describedby]="idPrefix() + '-reference-hint'" />
        <small [id]="idPrefix() + '-reference-hint'" class="asf-hint">
          {{ referenceLength() }} / {{ max }} characters
        </small>
      </div>
      <div class="col-12 col-sm-3">
        <label class="form-label" [for]="idPrefix() + '-date'">Source date</label>
        <input [id]="idPrefix() + '-date'" type="date" class="form-control"
               [value]="date()" (input)="date.set(valueOf($event))" [max]="today()"
               [attr.aria-describedby]="idPrefix() + '-date-hint'" />
        <small [id]="idPrefix() + '-date-hint'" class="asf-hint">Day of the meeting or e-mail.</small>
      </div>
      @if (problem(); as p) {
        <div class="col-12">
          <div class="asf-problem" role="alert">
            <i class="bi bi-exclamation-circle asf-problem__icon" aria-hidden="true"></i>{{ p }}
          </div>
        </div>
      }
    </fieldset>
  `,
  styles: [`
    .asf { border: 0; padding: 0; min-width: 0; }
    .asf-hint {
      display: block;
      margin-top: 0.25rem;
      font-size: 0.8125rem;
      line-height: 1.35;
      color: var(--t2);
    }
    /* As the actual-dates problem: body text in --t1 on a light --err tint. */
    .asf-problem {
      display: flex;
      align-items: baseline;
      gap: 0.5rem;
      padding: 0.375rem 0.5rem;
      border-left: 3px solid var(--err);
      border-radius: var(--r-sm, 0.25rem);
      background: rgba(var(--errr), 0.1);
      font-size: 0.8125rem;
      line-height: 1.35;
      color: var(--t1);
    }
    .asf-problem__icon { color: var(--err); }
  `],
})
export class ActionSourceFieldsComponent {
  /** Prefix for the control ids (unique per page). */
  readonly idPrefix  = input('source');
  readonly source    = model<ActionSource>(ActionSource.Manual);
  readonly reference = model('');
  /** `yyyy-MM-dd` or ''. */
  readonly date      = model('');
  /** Today in the workspace calendar's time zone (`todayInTimeZone`). */
  readonly today     = input.required<string>();
  /** The stored date of an existing item: an unchanged date is not checked (as on the server). */
  readonly originalDate = input('');
  readonly disabled  = input(false);

  readonly options = ACTION_SOURCE_OPTIONS;
  readonly max = SOURCE_REFERENCE_MAX;

  readonly referenceLength = computed(() => cleanSourceReference(this.reference()).length);
  readonly problem = computed(() => actionSourceProblem(
    { source: this.source(), reference: this.reference(), date: this.date() }, this.today(), this.originalDate()));

  valueOf(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  numberOf(event: Event): ActionSource {
    return Number((event.target as HTMLSelectElement).value) as ActionSource;
  }
}
