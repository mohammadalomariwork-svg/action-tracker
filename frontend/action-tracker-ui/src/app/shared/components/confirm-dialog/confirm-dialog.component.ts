import { Component, input, output, ElementRef, ViewChild, AfterViewInit, OnDestroy } from '@angular/core';

// Bootstrap's JS is loaded globally via angular.json scripts
declare const bootstrap: any;

/**
 * The shared confirm dialog: `open()`, then one `(confirmed)` answer per opening — true for Confirm,
 * false for Cancel and the ✕. Escape closes it without an answer.
 *
 * Focus: after an answer the caller places focus (as before HK-2). After Escape — no answer, so the
 * caller cannot — the dialog gives focus back to the element that had it when the dialog opened
 * (WO-2026-15 HK-2).
 */
@Component({
  selector: 'app-confirm-dialog',
  standalone: true,
  templateUrl: './confirm-dialog.component.html',
  styleUrl: './confirm-dialog.component.scss',
})
export class ConfirmDialogComponent implements AfterViewInit, OnDestroy {
  readonly title = input<string>('Confirm');
  readonly message = input<string>('Are you sure you want to proceed?');
  readonly confirmLabel = input<string>('Confirm');
  readonly cancelLabel = input<string>('Cancel');
  readonly danger = input<boolean>(false);

  readonly confirmed = output<boolean>();

  @ViewChild('modalEl') modalEl!: ElementRef<HTMLElement>;

  private bsModal: any;

  // ── One opening, one answer (WO-2026-15 HK-2) ──────────────────────────────────────────────────────────────────────
  // Bootstrap ignores hide() while the modal is still fading in (backdrop, then dialog: ~0.5 s). An answer in that
  // time used to leave the dialog open, so a second press answered again. Now an opening takes one answer only —
  // also during the fade-out — and an answer given while it fades in closes it as soon as it is shown.

  /** From Bootstrap's `show` until the opening is answered or starts to hide. */
  private answerable = false;
  /** From Bootstrap's `show` until its `hide`; a `hidden` that arrives while a newer opening is on screen is stale. */
  private isOpen = false;
  /** From Bootstrap's `hide` until its `hidden` (the fade-out). */
  private closing = false;
  /** Bootstrap raised `show` during the current open() call. */
  private showRaised = false;
  /** Between `show` and `shown` (the fade-in), when Bootstrap ignores hide(). */
  private fadingIn = false;
  /** Close as soon as the fade-in ends. */
  private hideWhenShown = false;
  /** This opening was answered: the caller places focus. */
  private answered = false;
  /** The element that had focus when this opening started. */
  private opener: HTMLElement | null = null;
  /** Set on `hide` after Escape: where focus goes back once the modal is hidden. */
  private returnFocusTo: HTMLElement | null = null;

  private readonly listeners: [string, EventListener][] = [
    ['show.bs.modal', () => this.onShow()],
    ['shown.bs.modal', () => this.onShown()],
    ['hide.bs.modal', () => this.onHide()],
    ['hidden.bs.modal', () => this.onHidden()],
    ['mousedown', event => this.onPress(event)],
  ];

  ngAfterViewInit(): void {
    // Bootstrap appends the backdrop to <body> (z-index 1050). Left inside the
    // page, the modal is trapped in app-layout's stacking context (z-index 1)
    // and sits under its own backdrop, so it cannot be clicked. Move it to
    // <body> as Bootstrap recommends; Angular keeps its bindings on the node.
    const el = this.modalEl.nativeElement;
    document.body.appendChild(el);
    this.bsModal = new bootstrap.Modal(el, { backdrop: 'static' });
    for (const [type, fn] of this.listeners) el.addEventListener(type, fn);
  }

  ngOnDestroy(): void {
    const el = this.modalEl?.nativeElement;
    for (const [type, fn] of this.listeners) el?.removeEventListener(type, fn);
    this.bsModal?.dispose();
    // No longer inside the host element, so Angular will not remove it.
    el?.remove();
  }

  open(): void {
    this.showRaised = false;
    this.bsModal?.show();
    // Bootstrap raises `show` synchronously when it starts an opening, and ignores show() while it is busy with
    // one (open, fading in or out). A Modal that raised nothing and is not busy with one of ours — a stand-in for
    // Bootstrap, as some specs use — still starts an opening, so it takes its one answer as before.
    if (!this.showRaised && !this.isOpen && !this.closing) {
      this.answerable = true;
      this.answered = false;
    }
  }

  close(): void {
    // While fading in Bootstrap would ignore it: close as soon as the dialog is shown.
    if (this.fadingIn) { this.hideWhenShown = true; return; }
    this.bsModal?.hide();
  }

  onConfirm(): void {
    this.answer(true);
  }

  onCancel(): void {
    this.answer(false);
  }

  private answer(value: boolean): void {
    if (!this.answerable) return;
    this.answerable = false;
    this.answered = true;
    // Bootstrap focuses the dialog when its fade-in ends (the dialog's tabindex="-1" makes it focusable). Answered
    // already, it closes at once then — without the tabindex that focus() does nothing, so focus stays where it is
    // or where the caller moves it, as after an answer once shown.
    if (this.fadingIn) this.modalEl.nativeElement.removeAttribute('tabindex');
    this.confirmed.emit(value);
    this.close();
  }

  /**
   * A press on a dialog that has had its answer, or is closing, does nothing — it does not take focus either. A
   * mouse press focuses the button before its click, so the second click of a double click used to pull focus back
   * into the closing dialog, from where the caller had just put it, and it fell to the page when the dialog hid.
   */
  private onPress(event: Event): void {
    if (!this.answerable) event.preventDefault();
  }

  // ── Bootstrap's events ─────────────────────────────────────────────────────────────────────────────────────────────

  private onShow(): void {
    this.showRaised = true;
    this.closing = false;
    this.modalEl.nativeElement.setAttribute('tabindex', '-1');
    const active = document.activeElement;
    this.opener = active instanceof HTMLElement && active !== document.body ? active : null;
    this.answerable = true;
    this.answered = false;
    this.isOpen = true;
    this.fadingIn = true;
    this.hideWhenShown = false;
    this.returnFocusTo = null;
  }

  private onShown(): void {
    this.fadingIn = false;
    if (!this.hideWhenShown) return;
    this.hideWhenShown = false;
    this.bsModal?.hide();
    this.modalEl.nativeElement.setAttribute('tabindex', '-1');
  }

  private onHide(): void {
    this.answerable = false;
    this.isOpen = false;
    this.closing = true;
    this.returnFocusTo = this.answered ? null : this.opener;   // Escape: no answer, so the dialog gives focus back
    this.opener = null;
  }

  private onHidden(): void {
    if (!this.isOpen) this.closing = false;
    const target = this.returnFocusTo;
    this.returnFocusTo = null;
    if (this.isOpen || !target?.isConnected) return;
    // Only when focus was lost with the dialog: never take it from where someone else has put it.
    const active = document.activeElement;
    if (!active || active === document.body || this.modalEl.nativeElement.contains(active)) target.focus();
  }
}
