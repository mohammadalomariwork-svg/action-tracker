import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

/**
 * A panel widget's loading skeleton or failure message (WO-2026-11 D-2) — the
 * Overview's markup, shared by every panel widget. Renders nothing once the
 * data is there; the widget draws its content then.
 */
@Component({
  selector: 'app-widget-status',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (loading()) {
      <div class="chart-skel" aria-hidden="true"></div>
    } @else if (failed()) {
      <div class="empty-panel">
        <span class="empty-panel__icon"><i class="bi bi-exclamation-circle" aria-hidden="true"></i></span>
        <p>{{ failedText() }}</p>
        <button type="button" class="btn btn-sm btn-outline-primary" (click)="retry.emit()">Try again</button>
      </div>
    }
  `,
  styleUrl: './widget-status.component.scss',
})
export class WidgetStatusComponent {
  readonly loading    = input(false);
  readonly failed     = input(false);
  readonly failedText = input('This could not be loaded.');
  readonly retry      = output<void>();
}
