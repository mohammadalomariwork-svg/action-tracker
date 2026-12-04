import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

/**
 * What a panel widget shows instead of its content (WO-2026-11 D-2): the loading
 * skeleton, the failure with "Try again", or — loaded with nothing to draw — its
 * empty text (D-3).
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
    } @else if (emptyText()) {
      <p class="panel-empty">{{ emptyText() }}</p>
    }
  `,
  styleUrl: './widget-status.component.scss',
})
export class WidgetStatusComponent {
  readonly loading    = input(false);
  readonly failed     = input(false);
  readonly failedText = input('This could not be loaded.');
  readonly emptyText  = input('');
  readonly retry      = output<void>();
}
