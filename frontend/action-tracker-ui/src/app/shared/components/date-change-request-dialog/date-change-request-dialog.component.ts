import {
  ChangeDetectionStrategy, Component, Injector, afterNextRender, effect, inject, input, model, output, signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { WorkflowService } from '../../../services/workflow.service';
import type { WorkspaceCalendarRules } from '../../../services/workspace-calendar.service';
import { WorkingDayHintComponent } from '../working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../working-days/working-days.component';
import { nonWorkingDatesMessage } from '../../validators/working-day.validator';
import { showErrorHere } from '../../../core/http/server-reason';
import { dayOf } from '../../utils/schedule-baseline.util';

/**
 * `<app-date-change-request-dialog>` (WO-2026-11 P-4b, AM-6 rule 3) — the date-change request
 * for a project item whose planned dates the caller cannot change directly (an assignee or
 * creator who does not manage an Active / On Hold project). Shown where the item's
 * `plannedDatesFrozen` and `canRequestDateChange` are both true. The request is reviewed by
 * the project's managers (D1); the server checks working days and the item's milestone.
 * Errors show in the dialog (`showErrorHere`). Esc or Cancel closes; the caller restores focus.
 */
@Component({
  selector: 'app-date-change-request-dialog',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, WorkingDayHintComponent, WorkingDaysComponent],
  template: `
    @if (open()) {
      <div class="dcr-backdrop" (click)="close()"></div>
      <div class="dcr" role="dialog" aria-modal="true" aria-labelledby="dcr-title" aria-describedby="dcr-intro"
           (keydown.escape)="close()">
        <div class="dcr__header">
          <h2 id="dcr-title" class="dcr__title"><i class="bi bi-calendar-event me-2" aria-hidden="true"></i>Request a date change</h2>
          <button type="button" class="btn-close" aria-label="Close" (click)="close()"></button>
        </div>
        <div class="dcr__body">
          <p id="dcr-intro" class="dcr__intro">
            The project's managers review the request. The dates change only when it is approved.
          </p>
          <div class="row g-2">
            <div class="col-12 col-sm-6">
              <label class="form-label" for="dcr-start">New planned start</label>
              <input id="dcr-start" type="date" class="form-control" [ngModel]="start()" (ngModelChange)="start.set($event)" />
              <app-working-day-hint field="Requested planned start" [calendar]="calendar()" [date]="start()"
                                    [original]="originalStart()" (useDate)="start.set($event)" />
            </div>
            <div class="col-12 col-sm-6">
              <label class="form-label" for="dcr-end">New planned end <span class="text-danger" aria-hidden="true">*</span></label>
              <input id="dcr-end" type="date" class="form-control" aria-required="true" [min]="start() || ''"
                     [ngModel]="end()" (ngModelChange)="end.set($event)" />
              <app-working-day-hint field="Requested planned end" [calendar]="calendar()" [date]="end()"
                                    [original]="originalEnd()" (useDate)="end.set($event)" />
            </div>
          </div>
          <app-working-days [calendar]="calendar()" [start]="start()" [end]="end()" />
          <label class="form-label mt-3" for="dcr-reason">Reason <span class="text-danger" aria-hidden="true">*</span></label>
          <textarea id="dcr-reason" class="form-control" rows="3" maxlength="2000" aria-required="true"
                    placeholder="Why do the dates need to change?"
                    [ngModel]="reason()" (ngModelChange)="reason.set($event)"></textarea>
          @if (error(); as e) {
            <p class="dcr__error" role="alert">{{ e }}</p>
          }
        </div>
        <div class="dcr__footer">
          <button type="button" class="btn btn-outline-secondary" (click)="close()" [disabled]="sending()">Cancel</button>
          <button type="button" class="btn btn-primary" (click)="submit()" [disabled]="sending()">
            <i class="bi bi-send me-1" aria-hidden="true"></i>{{ sending() ? 'Sending…' : 'Send request' }}
          </button>
        </div>
      </div>
    }
  `,
  styles: [`
    .dcr-backdrop { position: fixed; inset: 0; background: var(--ov, rgba(0, 0, 0, 0.45)); z-index: 1065; }
    .dcr {
      position: fixed; z-index: 1070; top: 50%; left: 50%; transform: translate(-50%, -50%);
      width: min(560px, calc(100vw - 1.5rem)); max-height: calc(100vh - 2rem); overflow: auto;
      background: var(--bg); color: var(--t1); border: 1px solid var(--bd); border-radius: var(--r-lg, 0.5rem);
      box-shadow: var(--sh-modal);
    }
    .dcr__header, .dcr__footer { display: flex; align-items: center; gap: 0.5rem; padding: 0.75rem 1rem; }
    .dcr__header { justify-content: space-between; border-bottom: 1px solid var(--bd); }
    .dcr__footer { justify-content: flex-end; border-top: 1px solid var(--bd); }
    .dcr__title { margin: 0; font-size: 1.05rem; color: var(--th); }
    .dcr__body { padding: 1rem; }
    .dcr__intro { margin: 0 0 0.75rem; color: var(--t2); font-size: 0.875rem; }
    .dcr__error {
      margin: 0.75rem 0 0; padding: 0.5rem 0.65rem; border-radius: var(--r-sm, 0.25rem);
      color: var(--t1); background: rgba(var(--errr), 0.14); border-left: 3px solid var(--err); font-size: 0.875rem;
    }
  `],
})
export class DateChangeRequestDialogComponent {
  private readonly workflow = inject(WorkflowService);
  private readonly injector = inject(Injector);

  readonly open = model(false);
  readonly actionItemId = input.required<string>();
  readonly originalStart = input<string | null>(null);
  readonly originalEnd = input<string | null>(null);
  readonly calendar = input<WorkspaceCalendarRules | null>(null);
  /** The request was accepted (the page reloads its requests). */
  readonly submitted = output<void>();

  readonly start = signal('');
  readonly end = signal('');
  readonly reason = signal('');
  readonly error = signal<string | null>(null);
  readonly sending = signal(false);

  constructor() {
    // Fill the fields and move focus each time the dialog opens.
    effect(() => {
      if (!this.open()) return;
      this.start.set(dayOf(this.originalStart()));
      this.end.set(dayOf(this.originalEnd()));
      this.reason.set('');
      this.error.set(null);
      afterNextRender(() => document.getElementById('dcr-end')?.focus(), { injector: this.injector });
    });
  }

  close(): void {
    if (this.sending()) return;
    this.open.set(false);
  }

  submit(): void {
    const start = this.start();
    const end = this.end();
    if (!end) { this.error.set('Choose the new planned end.'); return; }
    if (start && end < start) { this.error.set('The planned end must be on or after the planned start.'); return; }
    if (start === dayOf(this.originalStart()) && end === dayOf(this.originalEnd())) {
      this.error.set('Change at least one of the dates.');
      return;
    }
    if (!this.reason().trim()) { this.error.set('Give a reason for the request.'); return; }
    const nonWorking = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Requested planned start', value: start, original: dayOf(this.originalStart()) },
      { field: 'Requested planned end',   value: end,   original: dayOf(this.originalEnd()) },
    ]);
    if (nonWorking) { this.error.set(nonWorking); return; }

    this.sending.set(true);
    this.error.set(null);
    this.workflow.createDateChangeRequest({
      actionItemId: this.actionItemId(), newStartDate: start || null, newDueDate: end, reason: this.reason().trim(),
    }).subscribe({
      next: () => {
        this.sending.set(false);
        this.open.set(false);
        this.submitted.emit();
      },
      error: err => {
        this.sending.set(false);
        this.error.set(showErrorHere(err) ?? 'The request could not be sent.');
      },
    });
  }
}
