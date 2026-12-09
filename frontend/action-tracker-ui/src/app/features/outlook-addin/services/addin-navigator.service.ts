import { Injectable, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { AddinOutcome } from '../models/outlook-addin.models';
import { ADDIN_BASE } from './addin-route-lock.service';

/** WO-2026-13 O-3: moves the pane to the screen a sign-in step ended with, carrying its sentence. */
@Injectable({ providedIn: 'root' })
export class AddinNavigator {
  private readonly router = inject(Router);

  /** The sentence for the screen just opened (an error or a note); null when there is none. */
  readonly message = signal<string | null>(null);

  /** Whether the start screen offers "Try again". */
  readonly retry = signal(false);

  go(outcome: AddinOutcome): Promise<boolean> {
    this.message.set(outcome.message ?? null);
    this.retry.set(!!outcome.retry);
    const path = outcome.screen === 'start' ? [ADDIN_BASE] : [ADDIN_BASE, outcome.screen];
    return this.router.navigate(path, { replaceUrl: true });
  }

  /** Clears the sentence once the user acts again. */
  clear(): void {
    this.message.set(null);
    this.retry.set(false);
  }
}
