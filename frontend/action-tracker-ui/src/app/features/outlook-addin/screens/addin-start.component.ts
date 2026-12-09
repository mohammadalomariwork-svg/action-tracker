import { DOCUMENT } from '@angular/common';
import { Component, ElementRef, Injector, OnInit, inject, signal, viewChild } from '@angular/core';
import { AddinNavigator } from '../services/addin-navigator.service';
import { AddinSessionService } from '../services/addin-session.service';
import { OfficeHostService } from '../services/office-host.service';
import { focusHeading } from './focus-heading';

/**
 * WO-2026-13 O-3: the pane's first screen — runs the sign-in order ({@link AddinSessionService.start}) and moves on;
 * stays only to say what went wrong, with "Try again".
 */
@Component({
  selector: 'app-addin-start',
  standalone: true,
  template: `
    <section class="addin-screen" aria-labelledby="addin-start-title">
      <h1 #heading id="addin-start-title" tabindex="-1">
        {{ nav.message() ? 'KUmmand Center could not open' : 'Opening KUmmand Center' }}
      </h1>
      @if (nav.message(); as message) {
        <div class="addin-alert" role="alert" id="addin-start-problem">{{ message }}</div>
        @if (nav.retry()) {
          <button type="button" class="addin-btn addin-btn--primary" id="addin-try-again" (click)="tryAgain()" [disabled]="busy()">
            Try again
          </button>
        }
      } @else {
        <div class="addin-status" role="status" aria-live="polite">
          <span class="addin-spinner" aria-hidden="true"></span>
          <span>Signing you in…</span>
        </div>
      }
    </section>
  `,
})
export class AddinStartComponent implements OnInit {
  protected readonly nav = inject(AddinNavigator);
  private readonly session = inject(AddinSessionService);
  private readonly office = inject(OfficeHostService);
  private readonly doc = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');
  protected readonly busy = signal(false);

  ngOnInit(): void {
    void this.run();
  }

  tryAgain(): void {
    // Office.js that did not load can only be loaded again with the page.
    if (this.office.state() === 'unavailable') {
      this.doc.defaultView?.location.reload();
      return;
    }
    this.nav.clear();
    void this.run();
  }

  private async run(): Promise<void> {
    this.busy.set(true);
    const outcome = await this.session.start();
    this.busy.set(false);
    await this.nav.go(outcome);
    if (outcome.screen === 'start') focusHeading(this.heading, this.injector);
  }
}
