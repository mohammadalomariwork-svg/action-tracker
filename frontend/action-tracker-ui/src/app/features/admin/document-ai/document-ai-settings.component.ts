import {
  ChangeDetectionStrategy, Component, DestroyRef, Injector, afterNextRender, computed, inject, signal,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';

import { DocumentAiConfigService } from '../../../services/document-ai-config.service';
import { DocumentAiConfig, DocumentAiTestResult } from '../../../models/document-ai.model';
import { ToastService } from '../../../core/services/toast.service';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { HasPermissionDirective } from '../../../shared/directives/has-permission.directive';
import { AdminBreadcrumbComponent } from '../components/shared/admin-breadcrumb/admin-breadcrumb.component';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
import { showErrorHere } from '../../../core/http/server-reason';
import {
  DOCUMENT_AI_API_KEY_MAX, DOCUMENT_AI_BASE_URL_MAX, DOCUMENT_AI_IMPORTS_MAX, DOCUMENT_AI_IMPORTS_MIN,
  DOCUMENT_AI_MAX_WAIT_MAX, DOCUMENT_AI_MAX_WAIT_MIN,
  DocumentAiField, DocumentAiFormValues, documentAiChanges, documentAiFieldErrors, documentAiFormOf, documentAiProblems,
} from '../../../shared/utils/document-ai-rules.util';

const FIELD_ORDER: readonly DocumentAiField[] = ['baseUrl', 'apiKey', 'maxWaitMinutes', 'importsPerUserPerHour'];
const FIELD_INPUT: Record<DocumentAiField, string> = {
  baseUrl: 'dai-base-url', apiKey: 'dai-api-key', maxWaitMinutes: 'dai-max-wait', importsPerUserPerHour: 'dai-imports',
};

/**
 * Admin Panel → AI document parsing (WO-2026-14 MM-4): the ConverterAPI connection of MM-1 —
 * address, key, the switch and the two limits — and the connection test.
 *
 * The page needs `DocumentAi.View`; the fields and buttons `DocumentAi.Edit` (without it the form
 * is read-only and has no buttons). **The key is write-only:** the field is a password field that
 * is never filled from an answer ("A key is saved" says one exists), a save sends it only when one
 * was typed — in the PUT's body, never in an address — and it is cleared after the save; nothing
 * logs it. A save sends only what changed (the API keeps every field left out). The test uses the
 * saved settings, so it waits until the changes are saved.
 */
@Component({
  selector: 'app-document-ai-settings',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, HasPermissionDirective, AdminBreadcrumbComponent, PageHeaderComponent],
  templateUrl: './document-ai-settings.component.html',
  styleUrl: './document-ai-settings.component.scss',
})
export class DocumentAiSettingsComponent {
  private readonly service    = inject(DocumentAiConfigService);
  private readonly toast      = inject(ToastService);
  private readonly permState  = inject(PermissionStateService);
  private readonly injector   = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);

  readonly baseUrlMax = DOCUMENT_AI_BASE_URL_MAX;
  readonly apiKeyMax  = DOCUMENT_AI_API_KEY_MAX;
  readonly waitMin    = DOCUMENT_AI_MAX_WAIT_MIN;
  readonly waitMax    = DOCUMENT_AI_MAX_WAIT_MAX;
  readonly importsMin = DOCUMENT_AI_IMPORTS_MIN;
  readonly importsMax = DOCUMENT_AI_IMPORTS_MAX;

  readonly config     = signal<DocumentAiConfig | null>(null);
  readonly loading    = signal(true);
  readonly loadFailed = signal(false);
  readonly form       = signal<DocumentAiFormValues>({ baseUrl: '', apiKey: '', isEnabled: false, maxWaitMinutes: '', importsPerUserPerHour: '' });
  readonly tried      = signal(false);
  readonly saving     = signal(false);
  /** The server's field sentences from a 400, until that field is changed. */
  readonly serverErrors = signal<Partial<Record<DocumentAiField, string>>>({});
  /** A refused or failed save (422, 409 …) or a 400 not about one field. */
  readonly saveError  = signal<string | null>(null);
  readonly saveConflict = signal(false);
  readonly testing    = signal(false);
  readonly testResult = signal<DocumentAiTestResult | null>(null);
  readonly testError  = signal<string | null>(null);
  /** Said to screen readers after a save or a test. */
  readonly announcement = signal('');

  private readonly permissions = toSignal(this.permState.permissions$, { initialValue: [] });
  readonly canEdit = computed(() => { this.permissions(); return this.permState.hasPermission('DocumentAi', 'Edit'); });

  /** What a save would send. */
  readonly changes = computed(() => {
    const saved = this.config();
    return saved ? documentAiChanges(saved, this.form()) : {};
  });
  readonly dirty = computed(() => Object.keys(this.changes()).length > 0);

  /** The client's checks (shown once Save was pressed) over the server's sentences of the last save. */
  readonly fieldErrors = computed<Partial<Record<DocumentAiField, string>>>(() => {
    const saved = this.config();
    const own = saved && this.tried() ? documentAiProblems(saved, this.form()) : {};
    return { ...this.serverErrors(), ...own };
  });

  readonly statusWord = computed(() => {
    const c = this.config();
    if (!c) return '';
    if (c.isActive) return 'On';
    return c.isEnabled ? 'Switched on, but not working' : 'Off';
  });

  constructor() {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.loadFailed.set(false);
    this.service.get()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: r => {
          this.loading.set(false);
          if (!r.data) { this.loadFailed.set(true); return; }
          this.applySaved(r.data);
        },
        error: () => { this.loading.set(false); this.loadFailed.set(true); },
      });
  }

  /** The saved settings on the form; the key field always empty. */
  private applySaved(config: DocumentAiConfig): void {
    this.config.set(config);
    this.form.set(documentAiFormOf(config));
    this.tried.set(false);
    this.serverErrors.set({});
    this.saveConflict.set(false);
  }

  setText(field: 'baseUrl' | 'apiKey' | 'maxWaitMinutes' | 'importsPerUserPerHour', event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.form.update(f => ({ ...f, [field]: value }));
    if (this.serverErrors()[field]) {
      const next = { ...this.serverErrors() };
      delete next[field];
      this.serverErrors.set(next);
    }
    this.saveError.set(null);
  }

  setEnabled(event: Event): void {
    const checked = (event.target as HTMLInputElement).checked;
    this.form.update(f => ({ ...f, isEnabled: checked }));
    this.saveError.set(null);
  }

  /** Puts the saved values back (the typed key is dropped). */
  discard(): void {
    const c = this.config();
    if (c) this.applySaved(c);
    this.saveError.set(null);
  }

  save(): void {
    const saved = this.config();
    if (!saved || this.saving() || !this.canEdit()) return;
    this.tried.set(true);
    this.saveError.set(null);
    const problems = documentAiProblems(saved, this.form());
    const first = FIELD_ORDER.find(f => problems[f]);
    if (first) {
      afterNextRender(() => document.getElementById(FIELD_INPUT[first])?.focus(), { injector: this.injector });
      return;
    }
    const body = this.changes();
    if (Object.keys(body).length === 0) return;
    this.saving.set(true);
    this.service.save(body).subscribe({
      next: r => {
        this.saving.set(false);
        if (r.data) this.applySaved(r.data);
        this.testResult.set(null);
        this.testError.set(null);
        const text = r.message || 'AI document parsing settings saved.';
        this.toast.success(text);
        this.announcement.set(text);
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        const reason = showErrorHere(err);
        if (err.status === 400 && err.error?.errors) {
          const { fields, other } = documentAiFieldErrors(err.error.errors);
          this.serverErrors.set(fields);
          if (other.length) this.saveError.set(other.join(' '));
          const firstField = FIELD_ORDER.find(f => fields[f]);
          afterNextRender(() => {
            if (firstField) document.getElementById(FIELD_INPUT[firstField])?.focus();
            else document.getElementById('dai-save-error')?.focus();
          }, { injector: this.injector });
          return;
        }
        this.saveConflict.set(err.status === 409);
        this.saveError.set(reason && [400, 403, 409, 422, 503].includes(err.status)
          ? reason
          : 'The settings could not be saved. Try again.');
        afterNextRender(() => document.getElementById('dai-save-error')?.focus(), { injector: this.injector });
      },
    });
  }

  /** The connection test: the saved settings — GetServerTime, then GetCapabilities. No document is sent. */
  test(): void {
    if (this.testing() || this.dirty() || !this.canEdit()) return;
    this.testing.set(true);
    this.testError.set(null);
    this.testResult.set(null);
    this.service.test().subscribe({
      next: r => {
        this.testing.set(false);
        this.testResult.set(r.data ?? null);
        this.announcement.set(r.data?.ok ? 'Connection test passed.' : 'Connection test failed.');
        afterNextRender(() => document.getElementById('dai-test-result')?.focus(), { injector: this.injector });
      },
      error: (err: HttpErrorResponse) => {
        this.testing.set(false);
        const reason = showErrorHere(err);
        this.testError.set(reason && [400, 403, 409, 422, 503].includes(err.status)
          ? reason
          : 'The connection test could not be run. Try again.');
        afterNextRender(() => document.getElementById('dai-test-result')?.focus(), { injector: this.injector });
      },
    });
  }

  stepLabel(step: string): string {
    switch (step) {
      case 'address': return 'Address';
      case 'serverTime': return 'Reaching the service';
      case 'apiKey': return 'API key';
      case 'capabilities': return 'Checking the key and what the service reads';
      default: return step;
    }
  }

  describedBy(field: DocumentAiField, help: string): string {
    return this.fieldErrors()[field] ? `${help} ${FIELD_INPUT[field]}-error` : help;
  }
}
