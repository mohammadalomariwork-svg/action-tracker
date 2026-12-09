import { Component, ElementRef, Injector, OnInit, inject, viewChild } from '@angular/core';
import { AddinSessionService, NO_ACCESS_MESSAGE } from '../services/addin-session.service';
import { focusHeading } from './focus-heading';

/**
 * WO-2026-13 O-3: `GET /context` answered 403 — the signed-in user lacks `OutlookAddin.Use`. A normal screen, not an
 * error; Sign out lets them use another account.
 */
@Component({
  selector: 'app-addin-no-access',
  standalone: true,
  template: `
    <section class="addin-screen" aria-labelledby="addin-no-access-title">
      <h1 #heading id="addin-no-access-title" tabindex="-1">No access to the Outlook add-in</h1>
      <p id="addin-no-access-text">{{ text }}</p>
      <button type="button" class="addin-btn addin-btn--secondary" id="addin-no-access-sign-out" (click)="signOut()">
        Sign out
      </button>
    </section>
  `,
})
export class AddinNoAccessComponent implements OnInit {
  protected readonly text = NO_ACCESS_MESSAGE;
  private readonly session = inject(AddinSessionService);
  private readonly injector = inject(Injector);
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');

  ngOnInit(): void {
    focusHeading(this.heading, this.injector);
  }

  signOut(): void {
    this.session.signOut();
  }
}
