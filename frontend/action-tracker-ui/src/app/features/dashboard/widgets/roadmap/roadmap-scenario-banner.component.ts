import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';

import { plural } from '../portfolio/portfolio-parts';
import { RoadmapScenarioStore } from './roadmap-scenario.store';

/**
 * WO-2026-12 W-7: "Scenario — not saved. Live plans are unchanged." on every roadmap widget while the scenario is on, with
 * the moves, when the figures were worked out (printed with them), and whether a request is on its way or failed. `controls`
 * (the roadmap the scenario runs on) adds "Try again" and "Back to the plan". Drawn only under the dashboard page's store.
 */
@Component({
  selector: 'app-roadmap-scenario-banner',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe],
  template: `
    <div class="rm-scn" [class.rm-scn--bad]="store.error() !== null">
      <i class="bi bi-signpost-split rm-scn__icon" aria-hidden="true"></i>
      <div class="rm-scn__text">
        <p class="rm-scn__lead"><strong>Scenario — not saved.</strong> Live plans are unchanged.</p>
        <p class="rm-scn__facts">
          <span>{{ movesWords() }}</span>
          @if (store.answer(); as a) {
            <span class="rm-scn__when"> · Worked out {{ a.computedAt | date:'d MMM y, HH:mm' }}</span>
          }
        </p>
        <p class="rm-scn__status" role="status">{{ status() }}</p>
      </div>
      @if (controls()) {
        <div class="rm-scn__tools">
          @if (store.error() !== null) {
            <button type="button" class="btn btn-sm btn-outline-primary rm-scn__retry" (click)="store.retry()">Try again</button>
          }
          @if (store.hasMoves()) {
            <button type="button" class="btn btn-sm btn-outline-secondary rm-scn__reset" (click)="store.resetAll()">
              <i class="bi bi-arrow-counterclockwise" aria-hidden="true"></i> Back to the plan
            </button>
          }
        </div>
      }
    </div>
  `,
  styleUrl: './roadmap-scenario-banner.component.scss',
})
export class RoadmapScenarioBannerComponent {
  readonly store = inject(RoadmapScenarioStore);
  /** The roadmap the scenario runs on: its banner offers "Try again" and "Back to the plan". */
  readonly controls = input(false);

  readonly movesWords = computed(() => {
    const n = this.store.moveCount();
    if (n > 0) return `${plural(n, 'move')} in this scenario.`;
    return this.controls() ? 'No moves yet: drag the end of a bar, a gate or a key milestone, or use the arrow keys on it.' : 'No moves yet.';
  });

  readonly status = computed(() => {
    if (this.store.pending()) return 'Working out the figures…';
    const error = this.store.error();
    return error === null ? '' : `The scenario could not be worked out.${error ? ' ' + error : ''}`;
  });
}
