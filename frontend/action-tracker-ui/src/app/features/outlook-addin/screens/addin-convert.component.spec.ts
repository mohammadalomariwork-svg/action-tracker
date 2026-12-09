import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { ActivatedRoute, Router } from '@angular/router';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { environment } from '../../../../environments/environment';
import { ConvertKind } from '../models/outlook-addin.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { AddinMailboxStore } from '../services/addin-mailbox.store';
import { FakeOutlookMailService } from '../services/fake-outlook-mail.service';
import { OutlookMailService } from '../services/outlook-mail.service';
import { o4 } from '../testing/o4-fixtures';
import { AddinConvertComponent } from './addin-convert.component';

const LINKS = `${environment.apiUrl}/outlook-addin/links`;

async function setup(kind: ConvertKind = 'action-item') {
  const router = { navigate: jasmine.createSpy('navigate').and.resolveTo(true) };
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      AddinMailboxStore,
      AddinFormState,
      FakeOutlookMailService,
      { provide: OutlookMailService, useExisting: FakeOutlookMailService },
      { provide: Router, useValue: router },
      { provide: ActivatedRoute, useValue: { snapshot: { data: { kind } } } },
    ],
  });
  const fake = TestBed.inject(FakeOutlookMailService);
  fake.delayMs = 0;
  const store = TestBed.inject(AddinMailboxStore);
  const http = TestBed.inject(HttpTestingController);
  // The pane was on home with the standard sample, then the user opened the form.
  store.openHome();
  await new Promise(r => setTimeout(r, 0));
  await Promise.resolve();
  http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
  store.closeHome();
  const f = TestBed.createComponent(AddinConvertComponent);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  await f.whenStable();
  f.detectChanges();
  return { f, fake, router, store, forms: TestBed.inject(AddinFormState), http };
}

const q = (f: ComponentFixture<unknown>, sel: string) => (f.nativeElement as HTMLElement).querySelector(sel) as HTMLElement | null;
const text = (el: Element | null) => (el?.textContent ?? '').replace(/\s+/g, ' ').trim();

function type(f: ComponentFixture<unknown>, value: string): void {
  const input = q(f, '#addin-convert-first') as HTMLInputElement;
  input.value = value;
  input.dispatchEvent(new Event('input'));
  f.detectChanges();
}

describe('Outlook add-in convert form frame (WO-2026-13 O-4)', () => {
  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
    document.querySelectorAll('app-addin-convert, .modal, .modal-backdrop').forEach(e => e.remove());
    document.body.classList.remove('modal-open');
  });

  it('opens on its e-mail: heading, the e-mail, the first field from the subject without RE: / FW:; nothing is sent', async () => {
    const { f, forms } = await setup('project');
    expect(text(q(f, 'h1'))).toBe('Create project');
    expect(document.activeElement).toBe(q(f, 'h1'));
    expect(text(q(f, 'label[for="addin-convert-first"]'))).toBe('Name');
    expect((q(f, '#addin-convert-first') as HTMLInputElement).value).toBe('Library wing refit — revised floor plan <phase 2>');
    expect(text(q(f, '#addin-convert-email'))).toContain('RE: FW: Library wing refit');
    expect(text(q(f, '#addin-convert-pending'))).toContain('Nothing is sent');
    expect(forms.open()).toBeTrue();
    expect(forms.dirty()).toBeFalse();
    f.destroy();
    expect(forms.open()).toBeFalse();
  });

  it('a change makes it dirty; typing the starting value back makes it clean', async () => {
    const { f, forms } = await setup();
    expect(text(q(f, 'label[for="addin-convert-first"]'))).toBe('Title');
    type(f, 'Floor plan follow-up');
    expect(forms.dirty()).toBeTrue();
    type(f, 'Library wing refit — revised floor plan <phase 2>');
    expect(forms.dirty()).toBeFalse();
  });

  it('untouched: another e-mail selected discards it (the pane goes home)', async () => {
    const { f, fake, router } = await setup();
    fake.select('second');
    f.detectChanges();
    expect(router.navigate).toHaveBeenCalledOnceWith(['/outlook-addin', 'home'], { replaceUrl: true });
    expect(q(f, '#addin-selection-changed')).toBeNull();
  });

  it('with changes: asks first — Keep this form stays with its e-mail; Discard and show the new e-mail goes home', async () => {
    const { f, fake, router, forms } = await setup();
    type(f, 'My own title');
    const input = q(f, '#addin-convert-first') as HTMLInputElement;
    input.focus();
    fake.select('second');
    f.detectChanges();
    expect(router.navigate).not.toHaveBeenCalled();
    const notice = q(f, '#addin-selection-changed')!;
    expect(notice.getAttribute('role')).toBe('status');
    expect(text(notice)).toContain('This form is still for “RE: FW: Library wing refit');
    expect(document.activeElement).withContext('the notice does not take focus').toBe(input);

    q(f, '#addin-keep-form')!.click();
    f.detectChanges();
    await f.whenStable();
    expect(q(f, '#addin-selection-changed')).toBeNull();
    expect(forms.dirty()).toBeTrue();
    expect(input.value).toBe('My own title');
    expect(text(q(f, '#addin-convert-email'))).toContain('Library wing refit');
    expect(document.activeElement).toBe(q(f, 'h1'));

    fake.select('standard');
    f.detectChanges();
    q(f, '#addin-show-new')!.click();
    expect(router.navigate).toHaveBeenCalledOnceWith(['/outlook-addin', 'home'], { replaceUrl: true });
  });

  it('Back: untouched goes home; with changes asks in the confirm dialog, Keep editing returns focus to Back', async () => {
    let { f, router } = await setup();
    q(f, '#addin-convert-back')!.click();
    expect(router.navigate).toHaveBeenCalledOnceWith(['/outlook-addin', 'home'], { replaceUrl: true });
    f.destroy();
    TestBed.resetTestingModule();

    ({ f, router } = await setup());
    type(f, 'Changed');
    // The shared dialog (its Bootstrap animation is its own business): opened by Back, answered through its output.
    const dialog = f.debugElement.query(By.directive(ConfirmDialogComponent)).componentInstance as ConfirmDialogComponent;
    spyOn(dialog, 'open');
    expect(text(document.querySelector('.modal .dialog-title'))).toBe('Discard this form?');
    q(f, '#addin-convert-back')!.click();
    expect(dialog.open).toHaveBeenCalledTimes(1);
    expect(router.navigate).not.toHaveBeenCalled();

    dialog.confirmed.emit(false);
    f.detectChanges();
    await f.whenStable();
    expect(router.navigate).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(q(f, '#addin-convert-back'));

    q(f, '#addin-convert-back')!.click();
    expect(dialog.open).toHaveBeenCalledTimes(2);
    dialog.confirmed.emit(true);
    expect(router.navigate).toHaveBeenCalledOnceWith(['/outlook-addin', 'home'], { replaceUrl: true });
  });
});
