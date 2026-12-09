import { DOCUMENT } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { showErrorHere } from '../../../core/http/server-reason';
import { AuthService } from '../../../core/services/auth.service';
import { AddinOutcome, OutlookAddinContext } from '../models/outlook-addin.models';
import { NaaAuthService, isUserCancel } from './naa-auth.service';
import { OfficeHostService } from './office-host.service';
import { OutlookAddinApiService } from './outlook-addin-api.service';

/** The sentence of the access screen (WO-2026-13 O-3). */
export const NO_ACCESS_MESSAGE =
  'You do not have access to the Outlook add-in. Ask your administrator for the OutlookAddin permission.';

export const OFFICE_UNAVAILABLE_MESSAGE =
  'Outlook did not start the add-in. Check your connection, then try again.';

export const CONTEXT_FAILED_MESSAGE = 'KUmmand Center could not be reached. Try again.';

export const MICROSOFT_FAILED_MESSAGE = 'Microsoft sign-in did not finish. Try again.';

export const MICROSOFT_CANCELLED_MESSAGE = 'Sign-in was cancelled.';

export const MICROSOFT_ONLY_IN_OUTLOOK_MESSAGE =
  'Microsoft sign-in works inside Outlook. Use a KUmmand Center account here.';

export const ACCOUNT_FAILED_MESSAGE = 'Invalid email or password. Please try again.';

export const EXCHANGE_FAILED_MESSAGE =
  'KUmmand Center could not sign you in with your Microsoft account. Try again.';

/** The page of this app that runs the web app's Microsoft sign-in inside the Office dialog. */
export const AUTH_DIALOG_PATH = 'outlook-addin/auth-dialog';

/**
 * Whether this is a production build. A production build outside Outlook shows only "Open this from Outlook" (owner,
 * 2026-12-09), so a page that frames the pane has nothing to click; a development build lets a developer sign in with a
 * KUmmand Center account in a plain tab. A token so specs can test both.
 */
export const ADDIN_PRODUCTION_BUILD = new InjectionToken<boolean>('ADDIN_PRODUCTION_BUILD', {
  providedIn: 'root',
  factory: () => environment.production,
});

/**
 * WO-2026-13 O-3: signs the user in to KUmmand Center from the task pane, in this order —
 *
 * 1. a valid session already in the pane's storage → continue;
 * 2. inside Outlook where NAA is offered: a token without any prompt, then the web app's own exchange
 *    (`POST /api/auth/azure-login`);
 * 3. the sign-in screen: "Sign in with Microsoft" — NAA's own popup where NAA works, the Office dialog elsewhere
 *    (owner, 2026-12-09) — or "Use a KUmmand Center account" (the existing local sign-in).
 *
 * Then `GET /api/outlook-addin/context`; 403 is the access screen, not an error. It wraps the existing
 * {@link AuthService} — the same storage, exchange, refresh (through the existing interceptor) and sign-out; it adds
 * no second sign-in implementation. In a pane, that storage is Outlook's, apart from the browser's: a session in the
 * web app is not assumed.
 */
@Injectable({ providedIn: 'root' })
export class AddinSessionService {
  private readonly auth = inject(AuthService);
  private readonly office = inject(OfficeHostService);
  private readonly naa = inject(NaaAuthService);
  private readonly api = inject(OutlookAddinApiService);
  private readonly doc = inject(DOCUMENT);
  private readonly production = inject(ADDIN_PRODUCTION_BUILD);

  /** What `GET /context` answered for the signed-in user; null while signed out. */
  readonly context = signal<OutlookAddinContext | null>(null);

  /** Set by {@link signOut}: the pane then waits for a button instead of signing straight back in. */
  private signedOut = false;

  /** Where the pane goes when it opens. */
  async start(): Promise<AddinOutcome> {
    const host = await this.office.ready();
    if (host === 'unavailable') return { screen: 'start', message: OFFICE_UNAVAILABLE_MESSAGE, retry: true };
    if (host !== 'outlook' && host !== 'other-host' && this.production) return { screen: 'open-from-outlook' };
    if (this.auth.isAuthenticated()) return this.loadContext();
    if (!this.signedOut && this.office.naaSupported()) {
      const token = await this.naa.silentToken();
      if (token) return this.exchange(token, 'quiet');
    }
    return { screen: 'sign-in' };
  }

  /** Whether "Sign in with Microsoft" can work here (inside an Office application). */
  microsoftAvailable(): boolean {
    return this.office.naaSupported() || this.office.dialogAvailable();
  }

  /** "Sign in with Microsoft": NAA's own popup where NAA works, else the Office dialog. */
  async signInWithMicrosoft(): Promise<AddinOutcome> {
    if (this.office.naaSupported()) {
      try {
        return await this.exchange(await this.naa.interactiveToken(), 'loud');
      } catch (error) {
        if (isUserCancel(error)) return { screen: 'sign-in', message: MICROSOFT_CANCELLED_MESSAGE };
        // NAA does not work on this client after all: the dialog below.
      }
    }
    if (!this.office.dialogAvailable()) return { screen: 'sign-in', message: MICROSOFT_ONLY_IN_OUTLOOK_MESSAGE };
    const result = await this.office.openAuthDialog(this.authDialogUrl());
    if (result.status === 'closed') return { screen: 'sign-in', message: MICROSOFT_CANCELLED_MESSAGE };
    if (result.status === 'error') return { screen: 'sign-in', message: result.message || MICROSOFT_FAILED_MESSAGE };
    return this.exchange(result.accessToken, 'loud');
  }

  /** "Use a KUmmand Center account": the existing local sign-in (`POST /api/auth/login`). */
  async signInWithAccount(email: string, password: string): Promise<AddinOutcome> {
    try {
      await firstValueFrom(this.auth.login({ email, password }));
    } catch (error) {
      return { screen: 'sign-in', message: showErrorHere(error) ?? ACCOUNT_FAILED_MESSAGE };
    }
    this.signedOut = false;
    return this.loadContext();
  }

  /**
   * Signs out through the existing {@link AuthService.logout} (revokes the refresh tokens, clears the storage).
   * Its move to the web app's `/login` is turned back to the pane's sign-in screen by {@link AddinRouteLock}.
   */
  signOut(): void {
    this.signedOut = true;
    this.context.set(null);
    this.auth.logout();
  }

  /** The dialog page's full address: same origin and base path as the pane; nothing else in it. */
  authDialogUrl(): string {
    return new URL(AUTH_DIALOG_PATH, this.doc.baseURI).href;
  }

  /** Exchanges a Microsoft token for KUmmand Center's own session, then reads the context. */
  private async exchange(accessToken: string, mode: 'quiet' | 'loud'): Promise<AddinOutcome> {
    try {
      await firstValueFrom(this.auth.loginWithAzureAd(accessToken));
    } catch (error) {
      const reason = showErrorHere(error);
      // Opening the pane: a refused exchange lands on the sign-in screen with the server's reason when it gave one.
      return { screen: 'sign-in', message: reason ?? (mode === 'loud' ? EXCHANGE_FAILED_MESSAGE : undefined) };
    }
    this.signedOut = false;
    return this.loadContext();
  }

  private async loadContext(): Promise<AddinOutcome> {
    try {
      this.context.set(await firstValueFrom(this.api.context()));
      return { screen: 'home' };
    } catch (error) {
      this.context.set(null);
      showErrorHere(error);
      const status = error instanceof HttpErrorResponse ? error.status : 0;
      if (status === 403) return { screen: 'no-access' };
      // 401: the existing interceptor tried a refresh and, when that failed, signed out.
      if (status === 401) return { screen: 'sign-in' };
      return { screen: 'start', message: CONTEXT_FAILED_MESSAGE, retry: true };
    }
  }
}
