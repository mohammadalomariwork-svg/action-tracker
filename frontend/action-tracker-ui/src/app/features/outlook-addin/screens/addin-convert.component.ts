import { Component, ElementRef, Injector, OnDestroy, OnInit, afterNextRender, inject, signal, viewChild } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { convertPath } from '../models/convert-paths';
import { ConvertKind } from '../models/outlook-addin.models';
import { OutlookEmail } from '../models/outlook-mail.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { AddinMailboxStore } from '../services/addin-mailbox.store';
import { ADDIN_BASE } from '../services/addin-route-lock.service';
import { focusHeading } from './focus-heading';

/**
 * WO-2026-13 O-4: the frame of the three convert forms — heading, the e-mail it was started from, its first field
 * (title / name from the subject without "RE:" / "FW:") and "Back to the e-mail". O-5 adds the rest of each form and
 * Create; until then nothing is sent from here.
 *
 * The frame keeps the e-mail it opened with. When another e-mail is selected in Outlook: untouched, it is discarded
 * (`AddinMailboxStore`); with changes, it asks — "Discard and show the new e-mail" or "Keep this form". "Back" with
 * changes asks in the shared confirm dialog.
 */
@Component({
  selector: 'app-addin-convert',
  standalone: true,
  imports: [ConfirmDialogComponent],
  template: `
    <section class="addin-screen" aria-labelledby="addin-convert-title">
      <h1 #heading id="addin-convert-title" tabindex="-1">{{ path.label }}</h1>

      @if (forms.selectionChanged()) {
        <div class="addin-note" role="status" id="addin-selection-changed">
          <p>You selected another e-mail in Outlook. This form is still for “{{ subject }}”.</p>
          <div class="addin-actions">
            <button type="button" class="addin-btn addin-btn--secondary" id="addin-show-new" (click)="showNew()">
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

      <div class="addin-form">
        <div>
          <label for="addin-convert-first">{{ path.titleLabel }}</label>
          <input #first id="addin-convert-first" class="form-control" type="text" autocomplete="off"
                 [value]="title()" (input)="onTitle($event)" />
        </div>
      </div>

      <p id="addin-convert-pending">
        The rest of this form and Create come in the next update. Nothing is sent to KUmmand Center from this screen.
      </p>

      <button #back type="button" class="addin-link" id="addin-convert-back" (click)="goBack()">Back to the e-mail</button>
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

  private readonly initialTitle = this.email ? (this.email.normalizedSubject.trim() || this.email.subject.trim()) : '';
  protected readonly title = signal(this.initialTitle);

  ngOnInit(): void {
    this.forms.enter();
    focusHeading(this.heading, this.injector);
  }

  ngOnDestroy(): void {
    this.forms.leave();
  }

  protected onTitle(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.title.set(value);
    this.forms.setDirty(value !== this.initialTitle);
  }

  protected goBack(): void {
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
