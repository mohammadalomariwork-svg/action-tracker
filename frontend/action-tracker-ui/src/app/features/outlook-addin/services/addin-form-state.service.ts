import { Injectable, signal } from '@angular/core';

/**
 * WO-2026-13 O-4: the open convert form, as the pinned pane needs to know it. A form says it is open ({@link enter}),
 * whether the user changed anything ({@link setDirty}) and that it closed ({@link leave}).
 *
 * When another e-mail is selected in Outlook (`AddinMailboxStore`): an untouched form is discarded and the pane shows the
 * new e-mail; a form with changes stays and asks first ({@link selectionChanged} → the form's notice).
 * **A new pane form (O-5) must call `enter` / `setDirty` / `leave`.**
 */
@Injectable()
export class AddinFormState {
  /** A convert form is on screen. */
  readonly open = signal(false);

  /** It holds changes the user made. */
  readonly dirty = signal(false);

  /** Another e-mail was selected while it held changes; the form asks what to do. */
  readonly selectionChanged = signal(false);

  enter(): void {
    this.open.set(true);
    this.dirty.set(false);
    this.selectionChanged.set(false);
  }

  setDirty(dirty: boolean): void {
    if (this.open()) this.dirty.set(dirty);
  }

  /** "Keep this form": the notice goes; the form stays with the e-mail it was started from. */
  keep(): void {
    this.selectionChanged.set(false);
  }

  leave(): void {
    this.open.set(false);
    this.dirty.set(false);
    this.selectionChanged.set(false);
  }
}
