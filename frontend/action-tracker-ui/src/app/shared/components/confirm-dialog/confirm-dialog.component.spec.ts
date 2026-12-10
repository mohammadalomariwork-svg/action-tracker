import { Component, ElementRef, Injector, ViewChild, afterNextRender, inject } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ConfirmDialogComponent } from './confirm-dialog.component';

@Component({
  standalone: true,
  imports: [ConfirmDialogComponent],
  template: `
    <app-confirm-dialog title="Plain" message="Nothing else." />
    <app-confirm-dialog title="With a field" message="Say why.">
      <label for="cd-spec-reason">Reason</label><input id="cd-spec-reason" />
    </app-confirm-dialog>
  `,
})
class HostComponent {}

describe('ConfirmDialogComponent — optional projected content (WO-2026-15 CM-2)', () => {
  afterEach(() => document.querySelectorAll('.modal-backdrop').forEach(e => e.remove()));

  it('draws a caller\'s extra content in the body after the message, and nothing extra for every other caller', () => {
    const f = TestBed.createComponent(HostComponent);
    f.detectChanges();
    const bodies = [...document.querySelectorAll<HTMLElement>('.modal .dialog-body')];
    const plain = bodies.find(b => b.textContent!.includes('Nothing else.'))!;
    const withField = bodies.find(b => b.textContent!.includes('Say why.'))!;
    expect([...plain.children].map(c => c.tagName)).toEqual(['P']);
    expect([...withField.children].map(c => c.tagName)).toEqual(['P', 'LABEL', 'INPUT']);
    expect(withField.querySelector('#cd-spec-reason')).toBe(document.getElementById('cd-spec-reason'));
    f.destroy();
    expect(document.getElementById('cd-spec-reason')).withContext('removed with the dialog').toBeNull();
  });
});

/**
 * A caller as the real ones are: a button opens the dialog, `(confirmed)` records the answer and — when asked —
 * moves focus itself with `afterNextRender`, as the callers that restore focus do.
 */
@Component({
  standalone: true,
  imports: [ConfirmDialogComponent],
  template: `
    <button id="cd-opener" type="button" (click)="dialog.open()">Delete</button>
    <button id="cd-elsewhere" type="button">Elsewhere</button>
    <app-confirm-dialog #dialog title="Delete file" message="Delete it?" confirmLabel="Delete" [danger]="true"
                        (confirmed)="onAnswer($event)" />
  `,
})
class CallerComponent {
  @ViewChild('dialog') dialog!: ConfirmDialogComponent;
  readonly answers: boolean[] = [];
  moveFocusOnAnswer = false;
  private readonly injector = inject(Injector);
  private readonly host = inject(ElementRef<HTMLElement>);

  onAnswer(value: boolean): void {
    this.answers.push(value);
    if (this.moveFocusOnAnswer)
      afterNextRender(() => this.host.nativeElement.querySelector('#cd-elsewhere')!.focus(), { injector: this.injector });
  }
}

describe('ConfirmDialogComponent — one answer per opening, focus after Escape (WO-2026-15 HK-2)', () => {
  let f: ComponentFixture<CallerComponent>;
  let caller: CallerComponent;

  const modal = () => caller.dialog.modalEl.nativeElement;
  const opener = () => f.nativeElement.querySelector('#cd-opener') as HTMLButtonElement;
  const elsewhere = () => f.nativeElement.querySelector('#cd-elsewhere') as HTMLButtonElement;
  const confirmButton = () => modal().querySelector<HTMLButtonElement>('.dialog-footer .btn-danger')!;
  const cancelButton = () => modal().querySelector<HTMLButtonElement>('.dialog-footer .btn-cancel')!;
  const closeButton = () => modal().querySelector<HTMLButtonElement>('.btn-close-custom')!;

  /** Resolves on Bootstrap's next `type` event of the dialog (after the dialog's own handler ran). */
  const next = (type: 'shown' | 'hidden') => new Promise<void>((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error(`no ${type}.bs.modal within 3 s`)), 3000);
    modal().addEventListener(`${type}.bs.modal`, () => { clearTimeout(timer); resolve(); }, { once: true });
  });
  /** Two animation frames: Angular's coalesced change detection and `afterNextRender` have run. */
  const frames = () => new Promise<void>(r => requestAnimationFrame(() => requestAnimationFrame(() => r())));

  const isClosed = () =>
    !modal().classList.contains('show') && modal().style.display === 'none'
    && !document.querySelector('.modal-backdrop') && !document.body.classList.contains('modal-open');

  /** Opens the dialog the way a person does: focus on the button, then a click. */
  const openFromButton = () => { opener().focus(); opener().click(); };

  const pressEscape = () =>
    modal().dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', bubbles: true }));

  beforeEach(() => {
    f = TestBed.createComponent(CallerComponent);
    caller = f.componentInstance;
    f.autoDetectChanges(true);
  });

  afterEach(() => {
    f.destroy();
    document.querySelectorAll('.modal-backdrop').forEach(e => e.remove());
    document.body.classList.remove('modal-open');
  });

  // ── Item 1: the double answer ──────────────────────────────────────────────────────────────────────────────────────

  it('a Confirm pressed while the dialog still fades in answers once, and the dialog closes — further presses answer nothing', async () => {
    const shown = next('shown');
    const hidden = next('hidden');
    openFromButton();
    expect(modal().classList.contains('show')).withContext('still fading in').toBeFalse();

    confirmButton().click();
    confirmButton().click();
    cancelButton().click();
    closeButton().click();
    expect(caller.answers).withContext('one answer, the first').toEqual([true]);

    await shown;
    confirmButton().click();                         // shown for a moment, already answered
    await hidden;
    expect(isClosed()).withContext('the dialog closed').toBeTrue();
    confirmButton().click();
    cancelButton().click();
    expect(caller.answers).withContext('still one answer').toEqual([true]);
  });

  it('a Cancel pressed while it fades in answers false once and closes it too', async () => {
    const hidden = next('hidden');
    openFromButton();
    cancelButton().click();
    cancelButton().click();
    confirmButton().click();
    await hidden;
    expect(caller.answers).toEqual([false]);
    expect(isClosed()).toBeTrue();
  });

  it('once shown: one answer, and a press while it fades out answers nothing more', async () => {
    const shown = next('shown');
    openFromButton();
    await shown;
    const hidden = next('hidden');
    confirmButton().click();
    expect(modal().classList.contains('show')).withContext('fading out').toBeFalse();
    confirmButton().click();
    cancelButton().click();
    await hidden;
    expect(caller.answers).toEqual([true]);
    expect(isClosed()).toBeTrue();
  });

  it('every opening takes its own answer', async () => {
    let shown = next('shown');
    openFromButton();
    await shown;
    let hidden = next('hidden');
    cancelButton().click();
    await hidden;

    shown = next('shown');
    openFromButton();
    await shown;
    hidden = next('hidden');
    confirmButton().click();
    await hidden;

    expect(caller.answers).toEqual([false, true]);
  });

  it('Escape answers nothing, and no press during its fade-out answers either', async () => {
    const shown = next('shown');
    openFromButton();
    await shown;
    const hidden = next('hidden');
    pressEscape();
    confirmButton().click();
    await hidden;
    expect(caller.answers).toEqual([]);
    expect(isClosed()).toBeTrue();
  });

  // ── Item 2: focus after Escape ─────────────────────────────────────────────────────────────────────────────────────

  it('Escape gives focus back to the element that opened the dialog', async () => {
    const shown = next('shown');
    openFromButton();
    await shown;
    expect(modal().contains(document.activeElement)).withContext('focus is in the dialog while it is open').toBeTrue();

    const hidden = next('hidden');
    pressEscape();
    await hidden;
    expect(document.activeElement).toBe(opener());
    expect(caller.answers).toEqual([]);
  });

  it('Escape from a field inside the dialog gives focus back to the opener as well', async () => {
    const shown = next('shown');
    openFromButton();
    await shown;
    cancelButton().focus();
    const hidden = next('hidden');
    cancelButton().dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', bubbles: true }));
    await hidden;
    expect(document.activeElement).toBe(opener());
  });

  it('Escape never takes focus back from where something else put it while the dialog faded out', async () => {
    const shown = next('shown');
    openFromButton();
    await shown;
    const hidden = next('hidden');
    pressEscape();
    elsewhere().focus();
    await hidden;
    expect(document.activeElement).toBe(elsewhere());
  });

  it('Escape leaves focus alone when the opener is gone', async () => {
    const shown = next('shown');
    openFromButton();
    await shown;
    opener().remove();
    const hidden = next('hidden');
    pressEscape();
    await hidden;
    expect(document.activeElement).toBe(document.body);
  });

  // ── Item 3: every caller as before — after an answer the caller places focus ───────────────────────────────────────

  it('after an answer the dialog does not move focus: it stays where the caller puts it', async () => {
    caller.moveFocusOnAnswer = true;
    const shown = next('shown');
    openFromButton();
    await shown;
    const hidden = next('hidden');
    cancelButton().click();
    await hidden;
    await frames();
    expect(document.activeElement).toBe(elsewhere());
  });

  it('after an answer with no focus move by the caller, focus is not taken to the opener (as before HK-2)', async () => {
    const shown = next('shown');
    openFromButton();
    await shown;
    const hidden = next('hidden');
    confirmButton().focus();
    confirmButton().click();
    await hidden;
    await frames();
    expect(document.activeElement).not.toBe(opener());
  });

  it('an answer during the fade-in keeps the caller\'s focus move, although the dialog takes focus when shown', async () => {
    caller.moveFocusOnAnswer = true;
    const hidden = next('hidden');
    openFromButton();
    cancelButton().click();
    await hidden;
    await frames();
    expect(caller.answers).toEqual([false]);
    expect(document.activeElement).toBe(elsewhere());
  });

  it('the second press of a double click does not take focus back into the closing dialog', async () => {
    // A mouse press focuses its button before the click; once answered, the dialog cancels that, so focus stays
    // where the caller put it (it used to fall to the page when the dialog hid).
    const press = (b: HTMLElement) => b.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true }));
    caller.moveFocusOnAnswer = true;
    const shown = next('shown');
    openFromButton();
    await shown;
    expect(press(confirmButton())).withContext('before the answer a press is the browser\'s').toBeTrue();
    const hidden = next('hidden');
    confirmButton().click();
    expect(press(confirmButton())).withContext('after it, not').toBeFalse();
    expect(press(closeButton())).toBeFalse();
    confirmButton().click();
    await hidden;
    await frames();
    expect(caller.answers).toEqual([true]);
    expect(document.activeElement).toBe(elsewhere());
  });
});
