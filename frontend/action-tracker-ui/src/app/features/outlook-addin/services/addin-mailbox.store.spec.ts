import { HttpInterceptorFn, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, fakeAsync, flushMicrotasks, tick } from '@angular/core/testing';
import { Router } from '@angular/router';
import { tap } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { isShownHere } from '../../../core/http/server-reason';
import { o4 } from '../testing/o4-fixtures';
import { AddinFormState } from './addin-form-state.service';
import { AddinMailboxStore, LINKS_FAILED_MESSAGE, announcementFor } from './addin-mailbox.store';
import { FakeOutlookMailService } from './fake-outlook-mail.service';
import { OutlookMailService } from './outlook-mail.service';

const LINKS = `${environment.apiUrl}/outlook-addin/links`;
const STANDARD_ID = '<sample-standard-0001@ku-sample.invalid>';
const SECOND_ID = '<sample-second-0002@ku-sample.invalid>';

function setup() {
  const router = { navigate: jasmine.createSpy('navigate').and.resolveTo(true) };
  // Sees each failed response before the store does, as the app's error interceptor would.
  const failures: unknown[] = [];
  const watcher: HttpInterceptorFn = (req, next) => next(req).pipe(tap({ error: e => failures.push(e) }));
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([watcher])),
      provideHttpClientTesting(),
      AddinMailboxStore,
      AddinFormState,
      FakeOutlookMailService,
      { provide: OutlookMailService, useExisting: FakeOutlookMailService },
      { provide: Router, useValue: router },
    ],
  });
  const fake = TestBed.inject(FakeOutlookMailService);
  fake.delayMs = 0;
  return {
    store: TestBed.inject(AddinMailboxStore),
    forms: TestBed.inject(AddinFormState),
    http: TestBed.inject(HttpTestingController),
    fake,
    router,
    failures,
  };
}

/** Lets the fake's read (a 0 ms timer) and the promise chain after it finish. */
function settle(): void {
  tick(0);
  flushMicrotasks();
}

describe('AddinMailboxStore (WO-2026-13 O-4)', () => {
  afterEach(() => TestBed.inject(HttpTestingController, null)?.verify());

  it('home reads the selected e-mail once and its links with the message id only', fakeAsync(() => {
    const { store, http, fake } = setup();
    expect(store.openHome()).toBeFalse();
    expect(store.state()).toEqual({ kind: 'loading' });
    settle();
    expect(store.email()?.internetMessageId).toBe(STANDARD_ID);
    const req = http.expectOne(r => r.url === LINKS);
    // O-6 (owner decision 1): a POST with the message id in the body — nothing of the e-mail in the address.
    expect(req.request.method).toBe('POST');
    expect(req.request.params.keys()).toEqual([]);
    expect(req.request.urlWithParams).toBe(LINKS);
    expect(req.request.body).toEqual({ internetMessageId: STANDARD_ID });
    req.flush(o4().linksSome);
    expect(store.links()).toEqual({ kind: 'ready', records: o4().linksSome.data });

    // Home again on the same selection: no new read, the links again (a record may have been made meanwhile).
    store.closeHome();
    store.openHome();
    settle();
    expect(fake.reads).toBe(1);
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
    expect(store.links()).toEqual({ kind: 'ready', records: [] });
  }));

  it('items without a usable e-mail ask the server nothing', fakeAsync(() => {
    const { store, fake } = setup();
    for (const key of ['meeting', 'compose', 'no-message-id', 'appointment', 'none', 'failure'] as const) {
      fake.selected.set(key);
      void store.reload();
      settle();
      expect(store.email()).toBeNull();
      expect(store.links()).toEqual({ kind: 'idle' });
    }
  }));

  it('a pinned pane on home follows the selection: new e-mail, new links, an announcement; the old answer is dropped', fakeAsync(() => {
    const { store, http, fake } = setup();
    store.openHome();
    settle();
    const first = http.expectOne(r => r.url === LINKS);

    fake.select('second');
    settle();
    expect(first.cancelled).toBeTrue();
    expect(store.email()?.internetMessageId).toBe(SECOND_ID);
    expect(store.announcement()).toBe('Now showing the e-mail “Committee minutes — follow-up items”.');
    const second = http.expectOne(r => r.url === LINKS);
    expect(second.request.body).toEqual({ internetMessageId: SECOND_ID });
    second.flush(o4().linksNone);
    expect(store.links()).toEqual({ kind: 'ready', records: [] });
  }));

  it('a slow read overtaken by a newer selection is dropped', fakeAsync(() => {
    const { store, http, fake } = setup();
    fake.delayMs = 100;
    store.openHome();
    tick(50);
    fake.select('second');
    tick(50);
    flushMicrotasks();
    // The first read answered, but the selection had moved on: still loading the second.
    expect(store.state()).toEqual({ kind: 'loading' });
    tick(50);
    flushMicrotasks();
    expect(store.email()?.internetMessageId).toBe(SECOND_ID);
    http.expectOne(r => r.url === LINKS && (r.body as { internetMessageId?: string } | null)?.internetMessageId === SECOND_ID).flush(o4().linksNone);
  }));

  it('an untouched form is discarded: the pane goes home quietly and reads the new e-mail there', fakeAsync(() => {
    const { store, http, fake, forms, router } = setup();
    store.openHome();
    settle();
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
    store.closeHome();
    forms.enter();

    fake.select('second');
    expect(router.navigate).toHaveBeenCalledOnceWith(['/outlook-addin', 'home'], { replaceUrl: true });
    expect(forms.selectionChanged()).toBeFalse();
    forms.leave();
    expect(store.openHome()).withContext('quiet: opened by the selection, not by the user').toBeTrue();
    settle();
    expect(store.email()?.internetMessageId).toBe(SECOND_ID);
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
    // The next opening is the user's own.
    store.closeHome();
    expect(store.openHome()).toBeFalse();
    settle();
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
  }));

  it('a form with changes asks first: nothing is discarded or read until the user chooses', fakeAsync(() => {
    const { store, http, fake, forms, router } = setup();
    store.openHome();
    settle();
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
    store.closeHome();
    forms.enter();
    forms.setDirty(true);

    fake.select('second');
    settle();
    expect(forms.selectionChanged()).toBeTrue();
    expect(router.navigate).not.toHaveBeenCalled();
    expect(fake.reads).toBe(1);
    expect(store.email()?.internetMessageId).withContext('the form keeps its e-mail').toBe(STANDARD_ID);

    void store.showCurrent();
    expect(router.navigate).toHaveBeenCalledOnceWith(['/outlook-addin', 'home'], { replaceUrl: true });
    forms.leave();
    expect(store.openHome()).toBeFalse();
    settle();
    expect(store.email()?.internetMessageId).toBe(SECOND_ID);
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
  }));

  it('O-5: an untouched form that is creating its record is never discarded: it asks first, like one with changes', fakeAsync(() => {
    const { store, http, fake, forms, router } = setup();
    store.openHome();
    settle();
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
    store.closeHome();
    forms.enter();
    forms.setBusy(true);
    expect(forms.dirty()).toBeFalse();

    fake.select('second');
    settle();
    expect(forms.selectionChanged()).toBeTrue();
    expect(router.navigate).not.toHaveBeenCalled();
    expect(store.email()?.internetMessageId).toBe(STANDARD_ID);

    forms.setBusy(false);
    forms.leave();
    expect(forms.busy()).withContext('busy only while a form is open').toBeFalse();
    forms.setBusy(true);
    expect(forms.busy()).toBeFalse();
  }));

  it('outside home and forms (sign-in), a new selection is only noted; home reads it when it opens', fakeAsync(() => {
    const { store, http, fake } = setup();
    store.openHome();
    settle();
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
    store.closeHome();
    fake.select('second');
    settle();
    expect(fake.reads).toBe(1);
    http.expectNone(LINKS);
    store.openHome();
    settle();
    expect(fake.reads).toBe(2);
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
  }));

  it('a failed list shows the server\'s reason or the pane\'s own sentence, claimed so nothing toasts; Try again asks again', fakeAsync(() => {
    const { store, http, failures } = setup();
    store.openHome();
    settle();
    http.expectOne(r => r.url === LINKS).flush({ success: false, message: 'Not allowed here.' }, { status: 403, statusText: 'Forbidden' });
    expect(store.links()).toEqual({ kind: 'failed', message: 'Not allowed here.' });

    store.refreshLinks();
    http.expectOne(r => r.url === LINKS).flush(null, { status: 500, statusText: 'Server Error' });
    expect(store.links()).toEqual({ kind: 'failed', message: LINKS_FAILED_MESSAGE });

    expect(failures.length).toBe(2);
    expect(failures.every(isShownHere)).toBeTrue();
  }));

  it('announcements', () => {
    expect(announcementFor({ kind: 'none' })).toBe('No e-mail is selected.');
    expect(announcementFor({ kind: 'unsupported', reason: 'meeting' })).toBe('The selected item cannot be used with KUmmand Center.');
    expect(announcementFor({ kind: 'failed' })).toBe('Outlook did not give the pane the selected e-mail.');
    expect(announcementFor({ kind: 'loading' })).toBe('');
  });
});
