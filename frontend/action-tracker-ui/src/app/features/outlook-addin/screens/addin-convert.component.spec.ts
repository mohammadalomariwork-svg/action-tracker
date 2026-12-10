import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { ActivatedRoute, Router } from '@angular/router';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { f6 } from '../../../shared/testing/f6-fixtures';
import { ConvertKind } from '../models/outlook-addin.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { AddinMailboxStore } from '../services/addin-mailbox.store';
import { AddinSessionService } from '../services/addin-session.service';
import { FakeOutlookMailService } from '../services/fake-outlook-mail.service';
import { OutlookMailService } from '../services/outlook-mail.service';
import { FakeBackend, forgetRememberedWorkspaces, ok, route } from '../testing/o5-backend';
import { o3 } from '../testing/o3-fixtures';
import { o4 } from '../testing/o4-fixtures';
import { o5 } from '../testing/o5-fixtures';
import { AddinConvertComponent } from './addin-convert.component';

const LINKS = route('POST', '/outlook-addin/links');
const CONVERT_ITEM = route('POST', '/outlook-addin/action-items');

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
      { provide: AddinSessionService, useValue: { context: signal(o3().contextAll.data) } },
      { provide: Router, useValue: router },
      { provide: ActivatedRoute, useValue: { snapshot: { data: { kind } } } },
    ],
  });
  const fake = TestBed.inject(FakeOutlookMailService);
  fake.delayMs = 0;
  const store = TestBed.inject(AddinMailboxStore);
  const http = TestBed.inject(HttpTestingController);
  const backend = new FakeBackend(http)
    .on(LINKS, { body: o4().linksNone })
    .on(route('GET', '/outlook-addin/targets/workspaces'), { body: o5().workspacesItemOne })
    .on(route('GET', '/outlook-addin/targets/projects'), { body: o5().projectsPage1 })
    .on(route('POST', '/outlook-addin/targets/assignees'), { body: o5().assignees })
    .on(route('GET', /\/workspaces\/[^/]+\/calendar$/), { body: o5().calendar })
    .on(route('GET', /\/workspaces\/[^/]+\/project-managers$/), { body: o5().projectManagers })
    .on(route('GET', /\/workspaces\/[^/]+\/project-classifications$/), { body: o5().classifications })
    .on(route('GET', '/projects/org-unit-options'), { body: ok(f6().orgUnits) })
    .on(CONVERT_ITEM, { body: o5().itemCreated });
  // The pane was on home with the standard sample, then the user opened the form.
  store.openHome();
  await new Promise(r => setTimeout(r, 0));
  await Promise.resolve();
  http.expectOne(r => r.url.endsWith('/outlook-addin/links')).flush(o4().linksNone);
  store.closeHome();
  const f = TestBed.createComponent(AddinConvertComponent);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  await backend.run(f);
  return { f, fake, router, store, forms: TestBed.inject(AddinFormState), backend };
}

const q = (f: ComponentFixture<unknown>, sel: string) => (f.nativeElement as HTMLElement).querySelector(sel) as HTMLElement | null;
const text = (el: Element | null) => (el?.textContent ?? '').replace(/\s+/g, ' ').trim();

function type(f: ComponentFixture<unknown>, value: string): void {
  const input = q(f, '#addin-convert-first') as HTMLInputElement;
  input.value = value;
  input.dispatchEvent(new Event('input'));
  f.detectChanges();
}

/** The only workspace is preselected: a planned end and an assignee make the action-item form ready. */
async function fill(f: ComponentFixture<unknown>, backend: FakeBackend): Promise<void> {
  const end = q(f, '#addin-ai-end') as HTMLInputElement;
  end.value = '2027-01-14';
  end.dispatchEvent(new Event('input'));
  f.detectChanges();
  (q(f, '#addin-ai-suggestions button') as HTMLButtonElement).click();
  await backend.run(f);
}

describe('Outlook add-in convert screen (WO-2026-13 O-4 / O-5)', () => {
  beforeEach(forgetRememberedWorkspaces);
  afterEach(() => {
    forgetRememberedWorkspaces();
    TestBed.inject(HttpTestingController).verify();
    document.querySelectorAll('app-addin-convert, .modal, .modal-backdrop').forEach(e => e.remove());
    document.body.classList.remove('modal-open');
  });

  it('opens on its e-mail with the form of its path; heading focused', async () => {
    const { f, forms } = await setup('project');
    expect(text(q(f, 'h1'))).toBe('Create project');
    expect(document.activeElement).toBe(q(f, 'h1'));
    expect(q(f, 'app-addin-project-form')).not.toBeNull();
    expect(text(q(f, 'label[for="addin-convert-first"]'))).toBe('Name');
    expect((q(f, '#addin-convert-first') as HTMLInputElement).value).toBe('Library wing refit — revised floor plan <phase 2>');
    expect(text(q(f, '#addin-convert-email'))).toContain('RE: FW: Library wing refit');
    expect(forms.open()).toBeTrue();
    expect(forms.dirty()).toBeFalse();
    f.destroy();
    expect(forms.open()).toBeFalse();
  });

  it('each path draws its own form', async () => {
    let { f } = await setup('action-item');
    expect(text(q(f, 'h1'))).toBe('Create action item');
    expect(q(f, '#addin-ai-workspace')).not.toBeNull();
    f.destroy();
    TestBed.resetTestingModule();
    ({ f } = await setup('project-item'));
    expect(text(q(f, 'h1'))).toBe('Add action item to a project');
    expect(q(f, '#addin-ai-project-search')).not.toBeNull();
  });

  it('a change makes it dirty; typing the starting value back makes it clean', async () => {
    const { f, forms } = await setup();
    expect(text(q(f, 'label[for="addin-convert-first"]'))).toBe('Title');
    expect(forms.dirty()).withContext('the preselected workspace is not a change').toBeFalse();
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
    expect(q(f, '#addin-selection-busy')).toBeNull();
    expect(document.activeElement).withContext('the notice does not take focus').toBe(input);

    q(f, '#addin-keep-form')!.click();
    f.detectChanges();
    await f.whenStable();
    expect(q(f, '#addin-selection-changed')).toBeNull();
    expect(forms.dirty()).toBeTrue();
    expect(input.value).toBe('My own title');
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
    const dialog = f.debugElement.queryAll(By.directive(ConfirmDialogComponent))
      .map(d => d.componentInstance as ConfirmDialogComponent)
      .find(d => d.title() === 'Discard this form?')!;
    spyOn(dialog, 'open');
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

  it('while it creates: a new selection never discards it; Discard and Back wait; then the result', async () => {
    const { f, fake, router, forms, backend } = await setup();
    await fill(f, backend);
    backend.on(CONVERT_ITEM, 'hold');
    (q(f, '#addin-create') as HTMLButtonElement).click();
    await backend.run(f);
    expect(forms.busy()).toBeTrue();

    fake.select('second');
    f.detectChanges();
    expect(router.navigate).not.toHaveBeenCalled();
    expect(text(q(f, '#addin-selection-busy'))).toBe('Wait until the record is saved.');
    expect((q(f, '#addin-show-new') as HTMLButtonElement).disabled).toBeTrue();
    expect((q(f, '#addin-convert-back') as HTMLButtonElement).disabled).toBeTrue();

    backend.held[0].flush(o5().itemCreated);
    await backend.run(f);
    expect(forms.busy()).toBeFalse();
    expect(text(q(f, 'h1'))).toBe('Action item created');
    expect(text(q(f, '#addin-result-code'))).toBe('ACT-160');
    expect((q(f, '#addin-show-new') as HTMLButtonElement).disabled).toBeFalse();
  });

  it('created: the result, heading focused; Create another opens a fresh form of the same path', async () => {
    const { f, forms, backend } = await setup();
    await fill(f, backend);
    type(f, 'My own title');
    (q(f, '#addin-create') as HTMLButtonElement).click();
    await backend.run(f);
    expect(text(q(f, 'h1'))).toBe('Action item created');
    expect(document.activeElement).toBe(q(f, 'h1'));
    expect(q(f, 'app-addin-action-item-form')).toBeNull();
    expect(forms.dirty()).toBeFalse();

    q(f, '#addin-result-another')!.click();
    await backend.run(f);
    expect(text(q(f, 'h1'))).toBe('Create action item');
    expect(document.activeElement).toBe(q(f, 'h1'));
    expect((q(f, '#addin-convert-first') as HTMLInputElement).value).toBe('Library wing refit — revised floor plan <phase 2>');
    expect(forms.dirty()).toBeFalse();
  });
});
