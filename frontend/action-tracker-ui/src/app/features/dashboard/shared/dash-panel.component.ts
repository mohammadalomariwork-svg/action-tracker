import { ChangeDetectionStrategy, Component, InjectionToken, Signal, computed, inject, input } from '@angular/core';

/** The title an administrator gave the stored widget around this panel (WO-2026-11 D-3); null = the panel's own. */
export const PANEL_TITLE = new InjectionToken<Signal<string | null>>('PANEL_TITLE');

/** What the widget around this panel says about the page's workspace filter (WO-2026-15 DB-1); null = nothing. */
export const PANEL_NOTE = new InjectionToken<Signal<string | null>>('PANEL_NOTE');

/** Titled card that holds one chart, list or table. */
@Component({
  selector: 'app-dash-panel',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="dp">
      <header class="dp__head">
        @if (icon()) {
          <span class="dp__icon" aria-hidden="true"><i [class]="icon()"></i></span>
        }
        <div class="dp__titles">
          <h2 class="dp__title">{{ heading() }}</h2>
          @if (subtitle()) {
            <p class="dp__sub">{{ subtitle() }}</p>
          }
          @if (note(); as n) {
            <p class="dp__note"><i class="bi bi-funnel" aria-hidden="true"></i> {{ n }}</p>
          }
        </div>
        <div class="dp__actions"><ng-content select="[panelActions]" /></div>
      </header>
      <div class="dp__body"><ng-content /></div>
    </section>
  `,
  styleUrl: './dash-panel.component.scss',
})
export class DashPanelComponent {
  readonly title    = input.required<string>();
  readonly subtitle = input<string>('');
  readonly icon     = input<string>('');

  private readonly override = inject(PANEL_TITLE, { optional: true });
  readonly heading = computed(() => this.override?.() || this.title());

  private readonly workspaceNote = inject(PANEL_NOTE, { optional: true });
  readonly note = computed(() => this.workspaceNote?.() ?? null);
}
