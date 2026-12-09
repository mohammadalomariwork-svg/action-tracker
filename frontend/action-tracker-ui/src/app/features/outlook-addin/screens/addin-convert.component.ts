import { Component, ElementRef, Injector, OnDestroy, OnInit, afterNextRender, inject, signal, viewChild } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { AddinActionItemFormComponent } from '../convert/addin-action-item-form.component';
import { ConvertResultView } from '../convert/addin-convert-runner';
import { AddinConvertResultComponent } from '../convert/addin-convert-result.component';
import { AddinProjectFormComponent } from '../convert/addin-project-form.component';
import { convertPath } from '../models/convert-paths';
import { ConvertKind } from '../models/outlook-addin.models';
import { OutlookEmail } from '../models/outlook-mail.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { AddinMailboxStore } from '../services/addin-mailbox.store';
import { ADDIN_BASE } from '../services/addin-route-lock.service';
import { focusHeading } from './focus-heading';

/**
 * WO-2026-13 O-4 / O-5: the convert screen — heading, the e-mail it was started from, the form of its path
 * (`AddinActionItemFormComponent` for "Create action item" and "Add action item to a project",
 * `AddinProjectFormComponent` for "Create project"), then the result (`AddinConvertResultComponent`), and "Back to the
 * e-mail".
 *
 * The screen keeps the e-mail it opened with. When another e-mail is selected in Outlook: untouched, the form is
 * discarded (`AddinMailboxStore`); with changes — or while it is creating its record — it asks: "Discard and show the
 * new e-mail" or "Keep this form". "Back" with changes asks in the shared confirm dialog; neither can leave a form that
 * is creating its record. "Create another from this e-mail" opens a fresh form of the same path.
 */
@Component({
  selector: 'app-addin-convert',
  standalone: true,
  imports: [ConfirmDialogComponent, AddinActionItemFormComponent, AddinProjectFormComponent, AddinConvertResultComponent],
  template: `
    <section class="addin-screen" aria-labelledby="addin-convert-title">
      <h1 #heading id="addin-convert-title" tabindex="-1">{{ result() ? resultHeading() : path.label }}</h1>

      @if (forms.selectionChanged()) {
        <div class="addin-note" role="status" id="addin-selection-changed">
          <p>You selected another e-mail in Outlook. This form is still for “{{ subject }}”.</p>
          @if (forms.busy()) {
            <p id="addin-selection-busy">Wait until the record is saved.</p>
          }
          <div class="addin-actions">
            <button type="button" class="addin-btn addin-btn--secondary" id="addin-show-new" [disabled]="forms.busy()" (click)="showNew()">
              Discard and show the new e-mail
            </button>
            <button type="button" class="addin-btn addin-btn--secondary" id="addin-keep-form" (click)="keep()">
              Keep this form
            </button>
          </div>
        </div>
      }

      <div class="addin-card addin-from" id="addin-convert-email">
        <span class="addin-from__label">From the e-mail</span>
        <span class="addin-from__subject">{{ subject }}</span>
        @if (email?.sender; as sender) {
          <span class="addin-from__sender">{{ sender.name || sender.email }}</span>
        }
      </div>

      @if (result(); as view) {
        <app-addin-convert-result [view]="view" (another)="another()" />
      } @else if (email) {
        @for (n of [run()]; track n) {
          @if (path.kind === 'project') {
            <app-addin-project-form [email]="email" (created)="onCreated($event)" />
          } @else {
            <app-addin-action-item-form [email]="email" [mode]="path.kind === 'project-item' ? 'project' : 'standalone'"
                                        (created)="onCreated($event)" />
          }
        }
      }

      <button #back type="button" class="addin-link" id="addin-convert-back" [disabled]="forms.busy()" (click)="goBack()">
        Back to the e-mail
      </button>
    </section>

    <app-confirm-dialog #discardDialog title="Discard this form?" message="The changes you made on this form will be lost."
                        confirmLabel="Discard" cancelLabel="Keep editing" [danger]="true" (confirmed)="onDiscard($event)" />
  `,
})
export class AddinConvertComponent implements OnInit, OnDestroy {
  protected readonly forms = inject(AddinFormState);
  private readonly store = inject(AddinMailboxStore);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');
  private readonly back = viewChild<ElementRef<HTMLElement>>('back');
  private readonly discardDialog = viewChild.required<ConfirmDialogComponent>('discardDialog');

  protected readonly path = convertPath(inject(ActivatedRoute).snapshot.data['kind'] as ConvertKind);

  /** The e-mail this form was started from; it stays when Outlook's selection moves on. */
  protected readonly email: OutlookEmail | null = this.store.email();
  protected readonly subject = this.email ? (this.email.subject.trim() || '(No subject)') : '';

  /** What was created; null while the form is shown. */
  protected readonly result = signal<ConvertResultView | null>(null);
  /** Bumped by "Create another": a fresh form. */
  protected readonly run = signal(0);

  protected resultHeading(): string {
    const r = this.result();
    if (!r) return '';
    if (r.type === 'Project') return 'Project created';
    return this.path.kind === 'project-item' ? 'Action item added' : 'Action item created';
  }

  ngOnInit(): void {
    this.forms.enter();
    focusHeading(this.heading, this.injector);
  }

  ngOnDestroy(): void {
    this.forms.leave();
  }

  protected onCreated(view: ConvertResultView): void {
    this.result.set(view);
    this.forms.setDirty(false);
    // The records made from the e-mail changed: home reads them again when it opens.
    focusHeading(this.heading, this.injector);
  }

  protected another(): void {
    this.result.set(null);
    this.run.update(n => n + 1);
    this.forms.setDirty(false);
    focusHeading(this.heading, this.injector);
  }

  protected goBack(): void {
    if (this.forms.busy()) return;
    if (this.forms.dirty()) this.discardDialog().open();
    else void this.home();
  }

  protected onDiscard(confirmed: boolean): void {
    if (confirmed) {
      void this.home();
      return;
    }
    // The shared dialog does not give focus back.
    afterNextRender(() => this.back()?.nativeElement.focus(), { injector: this.injector });
  }

  protected showNew(): void {
    if (this.forms.busy()) return;
    void this.store.showCurrent();
  }

  protected keep(): void {
    this.forms.keep();
    // The button that had focus is gone with the notice.
    focusHeading(this.heading, this.injector);
  }

  private home(): Promise<boolean> {
    return this.router.navigate([ADDIN_BASE, 'home'], { replaceUrl: true });
  }
}
