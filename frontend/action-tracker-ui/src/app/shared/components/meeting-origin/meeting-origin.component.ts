import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { catchError, distinctUntilChanged, map, of, switchMap, tap } from 'rxjs';
import { showErrorHere } from '../../../core/http/server-reason';
import { ActionSourceName } from '../../../core/models/action-item.model';
import { ActionItemMeeting } from '../../../models/project-meeting.model';
import { ProjectMeetingService } from '../../../services/project-meeting.service';
import { meetingDayLabel } from '../../utils/project-meeting-rules.util';

/**
 * `<app-meeting-origin [actionItemId] [source]>` (WO-2026-14 MM-5) — on the action item page, in the header card
 * after `<app-email-origin>` and `<app-committee-origin>`: "From meeting — <title>, Meeting no. <n>, <date>,
 * Action <n>" for an item created from minutes, the title a link to the meeting's page under its project. Text only;
 * the minutes' words with `dir="auto"`.
 *
 * A Meeting item may come from a committee (CM-2's line) or from minutes (this one): both ask, each once per item and
 * only for source Meeting. `GET /api/action-items/{id}/meeting` answers one 404 for every item without a meeting the
 * caller sees; a 404 or any failure draws nothing and is claimed (`showErrorHere`) — no toast.
 */
@Component({
  selector: 'app-meeting-origin',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (meeting(); as m) {
      <div class="mo" id="meeting-origin">
        <i class="bi bi-journal-text mo__icon" aria-hidden="true"></i>
        <span class="mo__text">From meeting — <a class="mo__link" [routerLink]="['/projects', m.projectId, 'meetings', m.meetingId]"
          dir="auto">{{ m.title }}</a>@if (m.meetingNumber) {, Meeting no. <span dir="auto">{{ m.meetingNumber }}</span>}@if (day(m); as d) {, {{ d }}}@if (m.actionNumber) {, Action <span dir="auto">{{ m.actionNumber }}</span>}</span>
      </div>
    }
  `,
  styles: [`
    :host { display: block; }
    /* As <app-email-origin>'s and <app-committee-origin>'s line: under the header card's title row. */
    .mo {
      display: flex;
      align-items: baseline;
      gap: 0.4rem;
      margin-top: 0.75rem;
      padding-top: 0.75rem;
      border-top: 1px solid var(--bd);
      font-size: 0.875rem;
      color: var(--t2);
    }
    .mo__icon { color: var(--accent); }
    .mo__text { min-width: 0; overflow-wrap: anywhere; }
    .mo__link { color: var(--accent); font-weight: 600; }
    .mo__link:hover { text-decoration: none; }
    .mo__link:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; border-radius: 2px; }
  `],
})
export class MeetingOriginComponent {
  readonly actionItemId = input.required<string | null | undefined>();
  /** The item's `source`; the line is looked up only for a Meeting item. */
  readonly source = input.required<ActionSourceName | null | undefined>();

  private readonly service = inject(ProjectMeetingService);

  protected readonly meeting = signal<ActionItemMeeting | null>(null);

  private readonly asked = computed(() => ({ id: this.actionItemId() ?? '', meeting: this.source() === 'meeting' }));

  constructor() {
    toObservable(this.asked)
      .pipe(
        distinctUntilChanged((a, b) => a.id === b.id && a.meeting === b.meeting),
        tap(() => this.meeting.set(null)),
        switchMap(({ id, meeting }) => !id || !meeting ? of(null) : this.service.itemMeeting(id).pipe(
          map(res => res.data ?? null),
          catchError(err => {
            showErrorHere(err);
            return of(null);
          }),
        )),
        takeUntilDestroyed(),
      )
      .subscribe(m => this.meeting.set(m));
  }

  /** The meeting's day as words — never the DatePipe on a date-only value. */
  protected day(m: ActionItemMeeting): string | null {
    return meetingDayLabel(m.meetingDate);
  }
}
