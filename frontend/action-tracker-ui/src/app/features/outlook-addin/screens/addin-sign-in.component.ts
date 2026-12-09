import { Component, ElementRef, Injector, OnInit, inject, signal, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AddinOutcome } from '../models/outlook-addin.models';
import { AddinNavigator } from '../services/addin-navigator.service';
import { AddinSessionService } from '../services/addin-session.service';
import { focusHeading } from './focus-heading';

/**
 * WO-2026-13 O-3: the pane's sign-in screen — "Sign in with Microsoft" (inside Outlook: NAA's own popup where NAA
 * works, else the Office dialog) and "Use a KUmmand Center account" (the existing local sign-in; the app has no switch
 * for it, so it is offered as on the web login page).
 */
@Component({
  selector: 'app-addin-sign-in',
  standalone: true,
  imports: [ReactiveFormsModule],
  template: `
    <section class="addin-screen" aria-labelledby="addin-sign-in-title">
      <h1 #heading id="addin-sign-in-title" tabindex="-1">Sign in to KUmmand Center</h1>

      @if (nav.message(); as message) {
        <div class="addin-alert" role="alert" id="addin-sign-in-message">{{ message }}</div>
      }

      @if (microsoftAvailable) {
        <p>Use your Khalifa University Microsoft account.</p>
        <button type="button" class="addin-btn addin-btn--primary" id="addin-sign-in-microsoft"
                (click)="microsoft()" [disabled]="busy()">
          @if (busy() === 'microsoft') { <span class="addin-spinner" aria-hidden="true"></span> }
          Sign in with Microsoft
        </button>
      } @else {
        <p id="addin-outside-note">Microsoft sign-in works inside Outlook. Use a KUmmand Center account here.</p>
      }

      <button type="button" class="addin-link" id="addin-use-account"
              [attr.aria-expanded]="showAccount()" aria-controls="addin-account-form"
              (click)="toggleAccount()">
        Use a KUmmand Center account
      </button>

      @if (showAccount()) {
        <form class="addin-form" id="addin-account-form" [formGroup]="form" (ngSubmit)="account()" novalidate>
          <div>
            <label for="addin-email">E-mail</label>
            <input #email id="addin-email" class="form-control" type="email" formControlName="email"
                   autocomplete="username" [attr.aria-invalid]="invalid('email')"
                   [attr.aria-describedby]="invalid('email') ? 'addin-email-error' : null" />
            @if (invalid('email')) {
              <div class="addin-field-error" id="addin-email-error">Enter your e-mail address.</div>
            }
          </div>
          <div>
            <label for="addin-password">Password</label>
            <input id="addin-password" class="form-control" type="password" formControlName="password"
                   autocomplete="current-password" [attr.aria-invalid]="invalid('password')"
                   [attr.aria-describedby]="invalid('password') ? 'addin-password-error' : null" />
            @if (invalid('password')) {
              <div class="addin-field-error" id="addin-password-error">Enter your password.</div>
            }
          </div>
          <button type="submit" class="addin-btn addin-btn--secondary" id="addin-account-submit" [disabled]="busy()">
            @if (busy() === 'account') { <span class="addin-spinner" aria-hidden="true"></span> }
            Sign in
          </button>
        </form>
      }
    </section>
  `,
})
export class AddinSignInComponent implements OnInit {
  protected readonly nav = inject(AddinNavigator);
  private readonly session = inject(AddinSessionService);
  private readonly injector = inject(Injector);
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');
  private readonly emailInput = viewChild<ElementRef<HTMLElement>>('email');

  protected readonly microsoftAvailable = this.session.microsoftAvailable();
  protected readonly busy = signal<false | 'microsoft' | 'account'>(false);
  protected readonly showAccount = signal(!this.microsoftAvailable);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });

  ngOnInit(): void {
    focusHeading(this.heading, this.injector);
  }

  protected invalid(field: 'email' | 'password'): boolean {
    const control = this.form.controls[field];
    return control.invalid && control.touched;
  }

  toggleAccount(): void {
    this.showAccount.update(v => !v);
    if (this.showAccount()) focusHeading(this.emailInput, this.injector);
  }

  async microsoft(): Promise<void> {
    if (this.busy()) return;
    this.busy.set('microsoft');
    this.nav.clear();
    await this.finish(await this.session.signInWithMicrosoft());
  }

  async account(): Promise<void> {
    if (this.busy()) return;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set('account');
    this.nav.clear();
    const { email, password } = this.form.getRawValue();
    await this.finish(await this.session.signInWithAccount(email.trim(), password));
  }

  private async finish(outcome: AddinOutcome): Promise<void> {
    this.busy.set(false);
    await this.nav.go(outcome);
    // Still here: the sentence is new — bring the user back to the top of the screen.
    if (outcome.screen === 'sign-in') focusHeading(this.heading, this.injector);
  }
}
