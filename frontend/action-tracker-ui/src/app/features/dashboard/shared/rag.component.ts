import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

import { RagName } from '../../../models/portfolio-widget.model';

// WO-2026-12 W-1: RAG on screen — the one badge and the one mix every portfolio widget draws (W-2 to W-5 reuse them).
// Colours are the `--rag-*` theme tokens only; a RAG is always shown with its word, never by colour alone.

/** "Red" / "Amber" / "Green" with a dot, on a tint of its own tone. */
@Component({
  selector: 'app-rag-badge',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span [class]="'rag rag--' + tone()"><span class="rag__dot" aria-hidden="true"></span>{{ rag() }}</span>`,
  styleUrl: './rag.component.scss',
})
export class RagBadgeComponent {
  readonly rag = input.required<RagName | string>();
  readonly tone = computed(() => ragClass(this.rag()));
}

/** A bar split Green / Amber / Red with the three counts in words beside it (a stat tile, a table cell). */
@Component({
  selector: 'app-rag-mix',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="rag-mix" [class.rag-mix--stacked]="stacked()" [class.rag-mix--wrap]="wrap()">
      <span class="rag-mix__bar" aria-hidden="true">
        @if (total() > 0) {
          <span class="rag-mix__seg rag-mix__seg--green" [style.flex-grow]="green()"></span>
          <span class="rag-mix__seg rag-mix__seg--amber" [style.flex-grow]="amber()"></span>
          <span class="rag-mix__seg rag-mix__seg--red" [style.flex-grow]="red()"></span>
        }
      </span>
      <span class="rag-mix__words">
        <span class="rag-mix__n rag-mix__n--green">{{ green() }} Green</span><span class="visually-hidden">, </span>
        <span class="rag-mix__n rag-mix__n--amber">{{ amber() }} Amber</span><span class="visually-hidden">, </span>
        <span class="rag-mix__n rag-mix__n--red">{{ red() }} Red</span>
      </span>
    </span>
  `,
  styleUrl: './rag.component.scss',
})
export class RagMixComponent {
  readonly green = input(0);
  readonly amber = input(0);
  readonly red   = input(0);
  /** Words under the bar (a stat tile) instead of beside it (a table cell). */
  readonly stacked = input(false);
  /** The counts may wrap between items (a third-width table); otherwise they stay on one line. */
  readonly wrap = input(false);
  readonly total = computed(() => this.green() + this.amber() + this.red());
}

/** The tone class of a RAG word: `red`, `amber`, `green`, else `none`. */
export function ragClass(rag: string | null | undefined): 'red' | 'amber' | 'green' | 'none' {
  return rag === 'Red' ? 'red' : rag === 'Amber' ? 'amber' : rag === 'Green' ? 'green' : 'none';
}
