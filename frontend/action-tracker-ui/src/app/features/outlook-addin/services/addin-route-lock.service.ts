import { Injectable, inject } from '@angular/core';
import { NavigationStart, Router } from '@angular/router';
import { filter } from 'rxjs';

/** The pane's base route (child routes `/outlook-addin/…`). */
export const ADDIN_BASE = '/outlook-addin';

/** Whether a router URL belongs to the pane. */
export function isPaneUrl(url: string): boolean {
  return url === ADDIN_BASE || url.startsWith(`${ADDIN_BASE}/`) || url.startsWith(`${ADDIN_BASE}?`)
    || url.startsWith(`${ADDIN_BASE}#`);
}

/**
 * WO-2026-13 O-3: keeps a task pane on the pane's routes.
 *
 * Inside Outlook the whole app instance is the pane, but the shared code it reuses can send it elsewhere: the existing
 * `AuthService.logout()` (also called by the auth interceptor when a token refresh fails) moves to the web app's
 * `/login`, whose Microsoft button would redirect inside Outlook's frame. Any navigation away from `/outlook-addin`
 * is turned to the pane's sign-in screen instead — without changing the shared code.
 */
@Injectable({ providedIn: 'root' })
export class AddinRouteLock {
  private readonly router = inject(Router);
  private started = false;

  start(): void {
    if (this.started) return;
    this.started = true;
    this.router.events
      .pipe(filter((event): event is NavigationStart => event instanceof NavigationStart))
      .subscribe(event => {
        if (!isPaneUrl(event.url)) {
          void this.router.navigateByUrl(`${ADDIN_BASE}/sign-in`, { replaceUrl: true });
        }
      });
  }
}
