import { Component, OnInit, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ReactiveFormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { MsalService } from '@azure/msal-angular';

import { AuthService } from '../../../core/services/auth.service';
import { LoginRequest } from '../../../core/models/auth.models';
import { ThemeService } from '../../../services/theme.service';
import { environment } from '../../../../environments/environment';
import { DEMO_MODE } from '../../../../environments/demo-mode';
import { showErrorHere } from '../../../core/http/server-reason';

const MSAL_CONFIGURED =
  !!environment.msalConfig.auth.clientId &&
  !environment.msalConfig.auth.authority.includes('<TENANT_ID>');

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule],
  templateUrl: './login.component.html',
  styleUrl: './login.component.scss',
})
export class LoginComponent implements OnInit {
  private readonly fb           = inject(FormBuilder);
  private readonly authService  = inject(AuthService);
  private readonly msalService  = inject(MsalService);
  private readonly router       = inject(Router);
  private readonly themeService = inject(ThemeService);

  readonly form: FormGroup = this.fb.group({
    email:    ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(6)]],
  });

  /** DEMO-1: the demo build offers the system-account sign-in only. */
  protected readonly demoMode = DEMO_MODE;

  readonly loading     = signal(false);
  readonly msalLoading = signal(false);
  readonly errorMsg    = signal<string | null>(null);
  readonly showPwd     = signal(false);
  readonly isDark      = toSignal(this.themeService.isDark$, { initialValue: true });

  readonly currentYear = new Date().getFullYear();

  readonly features = [
    { icon: '📋', text: 'Track and manage action items across departments' },
    { icon: '📊', text: 'Real-time KPI dashboards for leadership' },
    { icon: '🔔', text: 'Automatic escalation for overdue actions' },
    { icon: '📁', text: 'Export reports for meetings and reviews' },
  ];

  // ── Lifecycle ──────────────────────────────────────────────────────────────

  ngOnInit(): void {
    if (this.authService.isAuthenticated()) {
      this.router.navigate(['/dashboard']);
    }
  }

  // ── Form accessors ─────────────────────────────────────────────────────────

  get email()    { return this.form.get('email')!;    }
  get password() { return this.form.get('password')!; }

  // ── Actions ────────────────────────────────────────────────────────────────

  togglePwd(): void {
    this.showPwd.update(v => !v);
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    this.errorMsg.set(null);

    const request = this.form.getRawValue() as LoginRequest;

    this.authService.login(request).subscribe({
      next: () => {
        this.loading.set(false);
        this.router.navigate(['/dashboard']);
      },
      error: (err) => {
        this.loading.set(false);
        this.errorMsg.set(showErrorHere(err) ?? 'Invalid email or password. Please try again.');
      },
    });
  }

  onMicrosoftLogin(): void {
    if (!MSAL_CONFIGURED) {
      this.errorMsg.set(
        'Microsoft login is not configured. Set clientId and authority in environment.ts.',
      );
      return;
    }

    this.msalLoading.set(true);
    this.errorMsg.set(null);

    // Redirect navigates the entire page to Microsoft and never returns here.
    // The response is processed by handleRedirectPromise() in app.config.ts
    // when the browser lands back on /auth_fallback.
    this.msalService
      .loginRedirect({ scopes: environment.msalScopes })
      .subscribe({
        error: (err) => {
          this.errorMsg.set(
            err?.error?.message ?? 'Microsoft sign-in failed. Please try again.',
          );
          this.msalLoading.set(false);
        },
      });
  }
}
