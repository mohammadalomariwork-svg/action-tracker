import { DOCUMENT } from '@angular/common';
import { Component, OnInit, ViewEncapsulation, inject, signal } from '@angular/core';
import { MsalService } from '@azure/msal-angular';
import { environment } from '../../../../environments/environment';
import { AUTH_DIALOG_SOURCE } from '../models/outlook-addin.models';
import { AUTH_DIALOG_PATH } from '../services/addin-session.service';
import { OfficeHostService } from '../services/office-host.service';

export const DIALOG_FAILED_MESSAGE = 'Microsoft sign-in did not finish. Try again.';

/**
 * WO-2026-13 O-3: the page the pane opens in the Office dialog where nested app authentication is not available.
 *
 * It runs the web app's normal Microsoft sign-in (the existing MSAL instance, a redirect to Microsoft and back to this
 * page — `redirectUri` = this page, which IT registers as a single-page-application redirect URI). Back on this page,
 * the app's start-up has already completed the redirect (`handleRedirectPromise` in `app.config.ts`, which also signs
 * this window in to the web app — accepted by the owner, 2026-12-09); MSAL hands the same result to this component,
 * whose Microsoft access token goes to the pane with `messageParent`. Nothing travels in a URL, nothing is logged.
 */
@Component({
  selector: 'app-addin-auth-dialog',
  standalone: true,
  encapsulation: ViewEncapsulation.None,
  styleUrl: '../shell/addin-shell.component.scss',
  template: `
    <div class="addin-dialog">
      <section class="addin-screen" aria-labelledby="addin-dialog-title">
        <h1 id="addin-dialog-title">KUmmand Center</h1>
        @if (problem(); as message) {
          <div class="addin-alert" role="alert" id="addin-dialog-problem">{{ message }}</div>
          <p>Close this window and try again from the add-in.</p>
        } @else {
          <div class="addin-status" role="status" aria-live="polite">
            <span class="addin-spinner" aria-hidden="true"></span>
            <span>Signing you in with Microsoft…</span>
          </div>
        }
      </section>
    </div>
  `,
})
export class AddinAuthDialogComponent implements OnInit {
  private readonly msal = inject(MsalService);
  private readonly office = inject(OfficeHostService);
  private readonly doc = inject(DOCUMENT);
  protected readonly problem = signal<string | null>(null);

  ngOnInit(): void {
    void this.run();
  }

  private async run(): Promise<void> {
    if (!this.office.dialogAvailable()) {
      this.problem.set('This page opens from the KUmmand Center add-in in Outlook.');
      return;
    }
    try {
      const result = await this.msal.instance.handleRedirectPromise();
      if (result?.accessToken) {
        this.office.messageParent({ source: AUTH_DIALOG_SOURCE, status: 'ok', accessToken: result.accessToken });
        return;
      }
      await this.msal.instance.loginRedirect({
        scopes: environment.msalScopes,
        redirectUri: new URL(AUTH_DIALOG_PATH, this.doc.baseURI).href,
        prompt: 'select_account',
      });
    } catch {
      this.problem.set(DIALOG_FAILED_MESSAGE);
      this.office.messageParent({ source: AUTH_DIALOG_SOURCE, status: 'error', message: DIALOG_FAILED_MESSAGE });
    }
  }
}
