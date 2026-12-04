import { Injectable, Injector, afterNextRender, inject, signal } from '@angular/core';

/**
 * Opens the New Action drawer of a dashboard (WO-2026-11 D-3). Provided by
 * DashboardViewComponent, so its header and any widget (Recent Items' empty state)
 * can offer the button while the one drawer sits outside the widgets.
 */
@Injectable()
export class NewActionLauncher {
  private readonly injector = inject(Injector);
  private opener: HTMLElement | null = null;

  readonly opened = signal(false);

  open(opener: HTMLElement): void {
    this.opener = opener;
    this.opened.set(true);
  }

  /** Closes the drawer and returns to the button that opened it. */
  close(): void {
    this.opened.set(false);
    afterNextRender(() => this.opener?.focus(), { injector: this.injector });
  }
}
