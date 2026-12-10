import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { catchError, distinctUntilChanged, of, switchMap, tap } from 'rxjs';
import { showErrorHere } from '../../../core/http/server-reason';
import { ActionSourceName } from '../../../core/models/action-item.model';
import { CommitteeOrigin } from '../../../models/committee-inbox.model';
import { CommitteeInboxService } from '../../../services/committee-inbox.service';
import { actionLabel, meetingLabel } from '../../utils/committee-inbox.util';

/**
 * `<app-committee-origin [actionItemId] [source]>` (WO-2026-15 CM-2) — on the action item page, in the header card
 * beside `<app-email-origin>`: "From committee — <committee> (<code>), Meeting <n>, <date>, Action <n>" for an item
 * created from the committee inbox. Text only; the committee's words with `dir="auto"`.
 *
 * Asks `GET /api/action-items/{id}/committee-origin` once per item, and only for an item whose source is Meeting —
 * the server answers 404 for every other item (`CommitteeInboxService.GetOriginAsync`). A 404 or any failure draws
 * nothing and is claimed (`showErrorHere`), so no toast: the line is extra information on a page that has loaded.
 */
@Component({
  selector: 'app-committee-origin',
  standalone: true,
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (origin(); as o) {
      <div class="co" id="committee-origin">
        <i class="bi bi-people co__icon" aria-hidden="true"></i>
        <span class="co__text">From committee — <span dir="auto">{{ o.committeeName }}</span> (<span dir="auto">{{ o.committeeCode }}</span>)@if (meeting(o); as m) {, <span dir="auto">{{ m }}</span>}, {{ o.meetingDate | date:'MMM d, y':'UTC' }}@if (action(o); as a) {, <span dir="auto">{{ a }}</span>}</span>
      </div>
    }
  `,
  styles: [`
    :host { display: block; }
    /* As <app-email-origin>'s line: under the header card's title row. */
    .co {
      display: flex;
      align-items: baseline;
      gap: 0.4rem;
      margin-top: 0.75rem;
      padding-top: 0.75rem;
      border-top: 1px solid var(--bd);
      font-size: 0.875rem;
      color: var(--t2);
    }
    .co__icon { color: var(--accent); }
    .co__text { min-width: 0; overflow-wrap: anywhere; }
  `],
})
export class CommitteeOriginComponent {
  readonly actionItemId = input.required<string | null | undefined>();
  /** The item's `source`; the line is looked up only for a Meeting item. */
  readonly source = input.required<ActionSourceName | null | undefined>();

  private readonly service = inject(CommitteeInboxService);

  protected readonly origin = signal<CommitteeOrigin | null>(null);
  protected readonly meeting = meetingLabel;
  protected readonly action = actionLabel;

  private readonly asked = computed(() => ({ id: this.actionItemId() ?? '', meeting: this.source() === 'meeting' }));

  constructor() {
    toObservable(this.asked)
      .pipe(
        distinctUntilChanged((a, b) => a.id === b.id && a.meeting === b.meeting),
        tap(() => this.origin.set(null)),
        switchMap(({ id, meeting }) => !id || !meeting ? of(null) : this.service.origin(id).pipe(
          catchError(err => {
            showErrorHere(err);
            return of(null);
          }),
        )),
        takeUntilDestroyed(),
      )
      .subscribe(origin => this.origin.set(origin));
  }
}
