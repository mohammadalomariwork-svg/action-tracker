import { DOCUMENT } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { AUTH_DIALOG_SOURCE } from '../models/outlook-addin.models';
import { OfficeGlobal } from './office-js.types';
import { fakeOffice } from '../testing/fake-office';
import { OFFICE_JS_LOADER, OFFICE_JS_URL, OfficeHostService, parseAuthDialogMessage } from './office-host.service';

describe('OfficeHostService (WO-2026-13 O-3)', () => {
  let win: Window & { Office?: OfficeGlobal };
  let loader: jasmine.Spy;
  let realPush: History['pushState'];
  let realReplace: History['replaceState'];

  function setup(office: OfficeGlobal | null, opts: { reject?: boolean } = {}) {
    loader = jasmine.createSpy('loader').and.callFake(() => {
      if (opts.reject) return Promise.reject(new Error('blocked'));
      win.Office = office ?? undefined;
      // What Office.js does when it loads: the history functions become null.
      (win.history as unknown as { pushState: unknown }).pushState = null;
      (win.history as unknown as { replaceState: unknown }).replaceState = null;
      return Promise.resolve();
    });
    TestBed.configureTestingModule({ providers: [{ provide: OFFICE_JS_LOADER, useValue: loader }] });
    return TestBed.inject(OfficeHostService);
  }

  beforeEach(() => {
    win = window as Window & { Office?: OfficeGlobal };
    delete win.Office;
    realPush = window.history.pushState;
    realReplace = window.history.replaceState;
  });

  afterEach(() => {
    delete win.Office;
    window.history.pushState = realPush;
    window.history.replaceState = realReplace;
  });

  it('loads Office.js once, puts back the history functions it removes, and reports Outlook', async () => {
    const service = setup(fakeOffice().office);
    const [a, b] = await Promise.all([service.ready(), service.ready()]);
    expect(a).toBe('outlook');
    expect(b).toBe('outlook');
    expect(loader).toHaveBeenCalledTimes(1);
    expect(window.history.pushState).toBe(realPush);
    expect(window.history.replaceState).toBe(realReplace);
    expect(service.state()).toBe('outlook');
  });

  it('O-6: keeps the platform Office reports, and none outside Office', async () => {
    const service = setup(fakeOffice({ platform: 'PC' }).office);
    expect(service.platform()).withContext('before Office is ready').toBeNull();
    await service.ready();
    expect(service.platform()).toBe('PC');
    TestBed.resetTestingModule();
    delete win.Office;
    const outside = setup(fakeOffice({ host: null, platform: 'OfficeOnline' }).office);
    await outside.ready();
    expect(outside.platform()).withContext('a plain browser tab').toBeNull();
    TestBed.resetTestingModule();
    delete win.Office;
    const none = setup(fakeOffice({ platform: null }).office);
    await none.ready();
    expect(none.platform()).toBeNull();
  });

  it('reports a plain browser tab as "outside" and another Office application as "other-host"', async () => {
    expect(await setup(fakeOffice({ host: null }).office).ready()).toBe('outside');
    TestBed.resetTestingModule();
    delete win.Office;
    expect(await setup(fakeOffice({ host: 'Word' }).office).ready()).toBe('other-host');
  });

  it('reports "unavailable" when the script cannot be loaded, without throwing, and keeps the history functions', async () => {
    const service = setup(null, { reject: true });
    expect(await service.ready()).toBe('unavailable');
    expect(window.history.pushState).toBe(realPush);
  });

  it('the real loader adds exactly Microsoft\'s CDN script to the head and resolves when it has loaded', async () => {
    TestBed.configureTestingModule({});
    const realLoader = TestBed.inject(OFFICE_JS_LOADER);
    const added: HTMLScriptElement[] = [];
    const doc = {
      createElement: (tag: string) => document.createElement(tag),
      head: { appendChild: (el: HTMLScriptElement) => { added.push(el); return el; } },
    } as unknown as Document;
    const done = realLoader(doc);
    expect(added.length).toBe(1);
    expect(added[0].src).toBe(OFFICE_JS_URL);
    expect(OFFICE_JS_URL).toBe('https://officeapis.public.onecdn.static.microsoft/1/office.js');
    added[0].onload?.(new Event('load'));
    await expectAsync(done).toBeResolved();
  });

  it('offers nested app authentication only inside Outlook and only when NestedAppAuth 1.1 is supported', async () => {
    const service = setup(fakeOffice({ sets: { NestedAppAuth: true } }).office);
    expect(service.naaSupported()).toBeFalse(); // not ready yet
    await service.ready();
    expect(service.naaSupported()).toBeTrue();
    TestBed.resetTestingModule();
    delete win.Office;
    const without = setup(fakeOffice({ sets: {} }).office);
    await without.ready();
    expect(without.naaSupported()).toBeFalse();
    TestBed.resetTestingModule();
    delete win.Office;
    const outside = setup(fakeOffice({ host: null, sets: { NestedAppAuth: true } }).office);
    await outside.ready();
    expect(outside.naaSupported()).toBeFalse();
    expect(outside.dialogAvailable()).toBeFalse();
  });

  describe('the sign-in dialog', () => {
    it('resolves with the token of our message from this origin and closes the dialog', async () => {
      const fake = fakeOffice();
      const service = setup(fake.office);
      await service.ready();
      const result = service.openAuthDialog('https://localhost:4200/outlook-addin/auth-dialog');
      expect(fake.calls.dialogUrl).toBe('https://localhost:4200/outlook-addin/auth-dialog');
      expect(fake.calls.dialogOptions).toEqual(jasmine.objectContaining({ displayInIframe: false }));
      fake.send({ source: AUTH_DIALOG_SOURCE, status: 'ok', accessToken: 'tok' }, 'https://evil.example');
      fake.send({ source: 'someone-else', status: 'ok', accessToken: 'tok' }, window.location.origin);
      fake.send('not json', window.location.origin);
      fake.send({ source: AUTH_DIALOG_SOURCE, status: 'ok', accessToken: 'good' }, window.location.origin);
      expect(await result).toEqual({ status: 'ok', accessToken: 'good' });
      expect(fake.calls.dialogClosed).toBe(1);
    });

    it('resolves "closed" when the user closes the dialog, and an error for other dialog events', async () => {
      const fake = fakeOffice();
      const service = setup(fake.office);
      await service.ready();
      const closed = service.openAuthDialog('u');
      fake.event(12006);
      expect(await closed).toEqual({ status: 'closed' });
      const stopped = service.openAuthDialog('u');
      fake.event(12002);
      expect((await stopped).status).toBe('error');
    });

    it('names a blocked dialog', async () => {
      const fake = fakeOffice({ openError: 12009 });
      const service = setup(fake.office);
      await service.ready();
      const result = await service.openAuthDialog('u');
      expect(result).toEqual({ status: 'error', message: 'The sign-in window was blocked. Allow it and try again.' });
    });

    it('messageParent restricts the message to this origin where DialogApi 1.2 allows it', async () => {
      const fake = fakeOffice({ sets: { 'DialogApi': true } });
      const service = setup(fake.office);
      await service.ready();
      service.messageParent({ source: AUTH_DIALOG_SOURCE, status: 'error', message: 'm' });
      expect(fake.calls.parentMessages[0].options).toEqual({ targetOrigin: window.location.origin });
      expect(JSON.parse(fake.calls.parentMessages[0].text)).toEqual({ source: AUTH_DIALOG_SOURCE, status: 'error', message: 'm' });
    });
  });

  it('parseAuthDialogMessage accepts only our two shapes', () => {
    expect(parseAuthDialogMessage(JSON.stringify({ source: AUTH_DIALOG_SOURCE, status: 'ok', accessToken: 't' })))
      .toEqual({ source: AUTH_DIALOG_SOURCE, status: 'ok', accessToken: 't' });
    expect(parseAuthDialogMessage(JSON.stringify({ source: AUTH_DIALOG_SOURCE, status: 'ok', accessToken: '' }))).toBeNull();
    expect(parseAuthDialogMessage(JSON.stringify({ source: AUTH_DIALOG_SOURCE, status: 'error' }))?.status).toBe('error');
    expect(parseAuthDialogMessage(JSON.stringify({ source: 'x', status: 'ok', accessToken: 't' }))).toBeNull();
    expect(parseAuthDialogMessage('{')).toBeNull();
    expect(parseAuthDialogMessage(42)).toBeNull();
  });

  it('reads Office\'s background colour, or null', async () => {
    const service = setup(fakeOffice({ theme: '#1f1f1f' }).office);
    await service.ready();
    expect(service.themeBackground()).toBe('#1f1f1f');
    expect(TestBed.inject(DOCUMENT)).toBe(document);
  });
});
