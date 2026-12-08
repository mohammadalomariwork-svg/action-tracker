import {
  AfterViewInit, ChangeDetectionStrategy, Component, ElementRef, Injector, OnDestroy,
  afterNextRender, computed, inject, output, signal, viewChild,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';

import { ToastService } from '../../../core/services/toast.service';
import { showErrorHere } from '../../../core/http/server-reason';
import { ProjectDecisionService } from '../../../services/project-decision.service';
import { DECISION_TEXT_MAX, ProjectDecision } from '../../../models/project-decision.model';
import { decideProblem } from '../../utils/project-decision-rules.util';
import { DocumentsSectionComponent } from '../documents-section/documents-section.component';

// Bootstrap's JS is loaded globally via angular.json scripts (also in the tests).
declare const bootstrap: {
  Modal: new (el: HTMLElement, opts?: object) => { show(): void; hide(): void; dispose(): void };
};

let nextId = 0;

/**
 * "Decide" (WO-2026-12 F-3) — one dialog for the project page's Decisions view and My Approvals.
 *
 * `open(decision, trigger)` shows the decision and a required decision text (at most 4,000
 * characters, the client copy in `project-decision-rules.util.ts`); Record decision sends
 * `POST …/decisions/{id}/decide`. Who may decide is the server's `canDecide` (the owner, a
 * sponsor of the project, Admin) — the host shows the button only then. A refusal is shown in
 * the dialog (`showErrorHere`, no toast); a 404 / 409 (gone, or decided / withdrawn meanwhile)
 * is also handed to the host through `refused` so it can reload. On success the dialog closes,
 * toasts and emits `decided`; the host moves focus. Cancelled, it returns focus to the trigger.
 *
 * The decision's files (2026-12-08) are listed read-only when it has any — they are added
 * and removed by the project's managers on the Decisions view, never here.
 *
 * Like `ConfirmDialogComponent` it moves its modal to `<body>`, so it is not trapped under
 * Bootstrap's backdrop. Every value is shown as text.
 */
@Component({
  selector: 'app-decide-dialog',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DocumentsSectionComponent],
  templateUrl: './decide-dialog.component.html',
  styleUrl: './decide-dialog.component.scss',
})
export class DecideDialogComponent implements AfterViewInit, OnDestroy {
  /** The decision as it is now, after a successful decide. */
  readonly decided = output<ProjectDecision>();
  /** The HTTP status of a 404 / 409 refusal — the host's list is out of date. */
  readonly refused = output<number>();

  private readonly service  = inject(ProjectDecisionService);
  private readonly toast    = inject(ToastService);
  private readonly injector = inject(Injector);

  private readonly modalEl = viewChild.required<ElementRef<HTMLElement>>('modalEl');
  private bsModal: InstanceType<typeof bootstrap.Modal> | null = null;

  readonly uid = `decide-${++nextId}`;
  readonly max = DECISION_TEXT_MAX;

  readonly decision = signal<ProjectDecision | null>(null);
  readonly text     = signal('');
  readonly tried    = signal(false);
  readonly saving   = signal(false);
  readonly error    = signal<string | null>(null);

  readonly length  = computed(() => this.text().trim().length);
  readonly problem = computed(() => this.tried() ? decideProblem(this.text()) : null);

  private trigger: HTMLElement | null = null;
  private succeeded = false;

  private readonly onShown  = () => this.focus(`${this.uid}-text`);
  private readonly onHide   = (e: Event) => { if (this.saving()) e.preventDefault(); };
  private readonly onHidden = () => {
    const target = this.trigger;
    this.trigger = null;
    if (!this.succeeded && target && document.contains(target) && !(target as HTMLButtonElement).disabled) target.focus();
  };

  ngAfterViewInit(): void {
    const el = this.modalEl().nativeElement;
    document.body.appendChild(el);
    this.bsModal = new bootstrap.Modal(el, { backdrop: 'static' });
    el.addEventListener('shown.bs.modal', this.onShown);
    el.addEventListener('hide.bs.modal', this.onHide);
    el.addEventListener('hidden.bs.modal', this.onHidden);
  }

  ngOnDestroy(): void {
    const el = this.modalEl().nativeElement;
    el.removeEventListener('shown.bs.modal', this.onShown);
    el.removeEventListener('hide.bs.modal', this.onHide);
    el.removeEventListener('hidden.bs.modal', this.onHidden);
    this.bsModal?.dispose();
    // No longer inside the host element, so Angular will not remove it.
    el.remove();
  }

  open(decision: ProjectDecision, trigger?: HTMLElement | null): void {
    this.decision.set(decision);
    this.text.set('');
    this.tried.set(false);
    this.error.set(null);
    this.saving.set(false);
    this.succeeded = false;
    this.trigger = trigger ?? null;
    this.bsModal?.show();
  }

  cancel(): void {
    if (this.saving()) return;
    this.bsModal?.hide();
  }

  setText(event: Event): void {
    this.text.set((event.target as HTMLTextAreaElement).value);
    this.error.set(null);
  }

  record(): void {
    const d = this.decision();
    if (!d || this.saving()) return;
    this.tried.set(true);
    if (decideProblem(this.text())) {
      afterNextRender(() => this.focus(`${this.uid}-text`), { injector: this.injector });
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    this.service.decide(d.projectId, d.id, this.text().trim()).subscribe({
      next: r => {
        this.saving.set(false);
        this.succeeded = true;
        this.bsModal?.hide();
        this.toast.success(`${d.decisionCode} decided.`);
        this.decided.emit(r?.data ?? { ...d, status: 'decided' });
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        this.error.set(showErrorHere(err) ?? 'The decision could not be recorded.');
        if (err.status === 404 || err.status === 409) this.refused.emit(err.status);
        afterNextRender(() => this.focus(`${this.uid}-error`), { injector: this.injector });
      },
    });
  }

  private focus(id: string): void {
    (document.getElementById(id) as HTMLElement | null)?.focus();
  }
}
