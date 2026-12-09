import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { IPublicClientApplication } from '@azure/msal-browser';
import { environment } from '../../../../environments/environment';
import { authInterceptor } from '../../../core/interceptors/auth.interceptor';
import { errorInterceptor } from '../../../core/interceptors/error.interceptor';
import { ToastService } from '../../../core/services/toast.service';
import { AUTH_DIALOG_SOURCE } from '../models/outlook-addin.models';
import { fakeOffice, FakeOfficeOptions } from '../testing/fake-office';
import { o3 } from '../testing/o3-fixtures';
import {
  ADDIN_PRODUCTION_BUILD,
  AddinSessionService,
  CONTEXT_FAILED_MESSAGE,
  MICROSOFT_CANCELLED_MESSAGE,
  MICROSOFT_ONLY_IN_OUTLOOK_MESSAGE,
  OFFICE_UNAVAILABLE_MESSAGE,
} from './addin-session.service';
import { NAA_CLIENT_FACTORY } from './naa-auth.service';
import { OFFICE_JS_LOADER } from './office-host.service';
import { OfficeGlobal } from './office-js.types';

const API = environment.apiUrl;
const CONTEXT = `${API}/outlook-addin/context`;
const AZURE = `${API}/auth/azure-login`;
const LOGIN = `${API}/auth/login`;

/** A JWT-shaped string the AuthService accepts as unexpired. */
function sessionToken(): string {
  const b64 = (o: object) => btoa(JSON.stringify(o)).replace(/=+$/, '');
  return `${b64({ alg: 'none' })}.${b64({ exp: Math.floor(Date.now() / 1000) + 3600 })}.sig`;
}

describe('AddinSessionService (WO-2026-13 O-3)', () => {
  let backend: HttpTestingController;
  let toast: jasmine.SpyObj<ToastService>;
  let naa: jasmine.SpyObj<IPublicClientApplication>;
  let fake: ReturnType<typeof fakeOffice>;
  const logged: unknown[][] = [];

  function setup(office: FakeOfficeOptions | 'unavailable' = {}, production = false): AddinSessionService {
    fake = fakeOffice(office === 'unavailable' ? {} : office);
    naa = jasmine.createSpyObj<IPublicClientApplication>('pca', ['acquireTokenSilent', 'acquireTokenPopup']);
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['error', 'success', 'warning', 'info']);
    TestBed.configureTestingModule({
      providers: [
        // AuthService.logout navigates to /login; any address is accepted here.
        provideRouter([{ path: '**', children: [] }]),
        provideHttpClient(withInterceptors([authInterceptor, errorInterceptor])),
        provideHttpClientTesting(),
        { provide: ToastService, useValue: toast },
        { provide: ADDIN_PRODUCTION_BUILD, useValue: production },
        {
          provide: OFFICE_JS_LOADER,
          useValue: () => {
            if (office === 'unavailable') return Promise.reject(new Error('blocked'));
            (window as unknown as { Office?: OfficeGlobal }).Office = fake.office;
            return Promise.resolve();
          },
        },
        { provide: NAA_CLIENT_FACTORY, useValue: () => Promise.resolve(naa) },
      ],
    });
    backend = TestBed.inject(HttpTestingController);
    return TestBed.inject(AddinSessionService);
  }

  /** Waits until the service has sent the request (it awaits Office.js and MSAL first). */
  async function request(url: string, method = 'GET'): Promise<TestRequest> {
    for (let i = 0; i < 100; i++) {
      const found = backend.match(r => r.url === url && r.method === method);
      if (found.length) return found[0];
      await new Promise(r => setTimeout(r));
    }
    throw new Error(`no ${method} ${url}`);
  }

  const settle = () => new Promise(r => setTimeout(r, 5));

  beforeEach(() => {
    localStorage.removeItem('access_token');
    localStorage.removeItem('refresh_token');
    localStorage.removeItem('auth_user');
    delete (window as unknown as { Office?: unknown }).Office;
    logged.length = 0;
    for (const level of ['log', 'info', 'warn', 'error', 'debug'] as const) {
      spyOn(console, level).and.callFake((...args: unknown[]) => { logged.push(args); });
    }
  });

  afterEach(() => {
    backend.verify();
    localStorage.removeItem('access_token');
    localStorage.removeItem('refresh_token');
    localStorage.removeItem('auth_user');
    delete (window as unknown as { Office?: unknown }).Office;
    // No token ever reaches the console.
    const text = JSON.stringify(logged);
    for (const secret of ['naa-silent', 'naa-popup', 'dialog-token', 'header.payload.signature', 'refresh-token-value']) {
      expect(text).not.toContain(secret);
    }
  });

  it('1. a valid session in the pane → reads the context → home, with no sign-in call', async () => {
    localStorage.setItem('access_token', sessionToken());
    localStorage.setItem('auth_user', JSON.stringify({ userId: 'u', email: 'e', displayName: 'n', loginProvider: 'AzureAD', roles: [], isAuthenticated: true }));
    const service = setup({ sets: { NestedAppAuth: true } });
    const outcome = service.start();
    (await request(CONTEXT)).flush(o3().contextAll);
    expect(await outcome).toEqual({ screen: 'home' });
    expect(service.context()?.user.name).toBe('Mariam Pane');
    expect(naa.acquireTokenSilent).not.toHaveBeenCalled();
  });

  it('2. no session, NAA offered → a silent token with the web app\'s scope → the existing exchange → context → home', async () => {
    const service = setup({ sets: { NestedAppAuth: true } });
    naa.acquireTokenSilent.and.resolveTo({ accessToken: 'naa-silent' } as never);
    const outcome = service.start();
    const exchange = await request(AZURE, 'POST');
    expect(exchange.request.body).toEqual({ accessToken: 'naa-silent' });
    expect(naa.acquireTokenSilent).toHaveBeenCalledWith({ scopes: environment.msalScopes });
    exchange.flush(o3().authOk);
    (await request(CONTEXT)).flush(o3().contextAll);
    expect(await outcome).toEqual({ screen: 'home' });
    expect(localStorage.getItem('access_token')).toBe('header.payload.signature');
  });

  it('no silent token → the sign-in screen; nothing is sent', async () => {
    const service = setup({ sets: { NestedAppAuth: true } });
    naa.acquireTokenSilent.and.rejectWith(new Error('interaction_required'));
    expect(await service.start()).toEqual({ screen: 'sign-in' });
  });

  it('NAA not offered → the sign-in screen without trying it', async () => {
    const service = setup({ sets: {} });
    expect(await service.start()).toEqual({ screen: 'sign-in' });
    expect(naa.acquireTokenSilent).not.toHaveBeenCalled();
  });

  it('403 from the context → the access screen, and no error toast', async () => {
    localStorage.setItem('access_token', sessionToken());
    const service = setup();
    const outcome = service.start();
    (await request(CONTEXT)).flush(null, { status: 403, statusText: 'Forbidden' });
    expect(await outcome).toEqual({ screen: 'no-access' });
    await settle();
    expect(toast.error).not.toHaveBeenCalled();
    expect(service.context()).toBeNull();
  });

  it('another failure of the context → the start screen with Try again', async () => {
    localStorage.setItem('access_token', sessionToken());
    const service = setup();
    const outcome = service.start();
    (await request(CONTEXT)).flush(null, { status: 500, statusText: 'Server error' });
    expect(await outcome).toEqual({ screen: 'start', message: CONTEXT_FAILED_MESSAGE, retry: true });
  });

  it('Office.js not loaded → the start screen with Try again', async () => {
    const service = setup('unavailable');
    expect(await service.start()).toEqual({ screen: 'start', message: OFFICE_UNAVAILABLE_MESSAGE, retry: true });
  });

  it('outside Outlook: a production build shows only "Open this from Outlook"; a development build the sign-in', async () => {
    expect(await setup({ host: null }, true).start()).toEqual({ screen: 'open-from-outlook' });
    TestBed.resetTestingModule();
    delete (window as unknown as { Office?: unknown }).Office;
    const dev = setup({ host: null }, false);
    expect(await dev.start()).toEqual({ screen: 'sign-in' });
    expect(dev.microsoftAvailable()).toBeFalse();
  });

  it('a refused exchange → the sign-in screen with the server\'s reason', async () => {
    const service = setup({ sets: { NestedAppAuth: true } });
    naa.acquireTokenSilent.and.resolveTo({ accessToken: 'naa-silent' } as never);
    const outcome = service.start();
    (await request(AZURE, 'POST')).flush(o3().authRefused, { status: 401, statusText: 'Unauthorized' });
    expect(await outcome).toEqual({ screen: 'sign-in', message: o3().authRefused.message });
  });

  describe('"Sign in with Microsoft"', () => {
    it('where NAA works: NAA\'s own popup, no dialog', async () => {
      const service = setup({ sets: { NestedAppAuth: true } });
      await service.start();
      naa.acquireTokenPopup.and.resolveTo({ accessToken: 'naa-popup' } as never);
      const outcome = service.signInWithMicrosoft();
      const exchange = await request(AZURE, 'POST');
      expect(exchange.request.body).toEqual({ accessToken: 'naa-popup' });
      expect(naa.acquireTokenPopup).toHaveBeenCalledWith({ scopes: environment.msalScopes });
      exchange.flush(o3().authOk);
      (await request(CONTEXT)).flush(o3().contextItemOnly);
      expect(await outcome).toEqual({ screen: 'home' });
      expect(fake.calls.dialogsOpened).toBe(0);
    });

    it('a cancelled NAA popup says so and opens no dialog', async () => {
      const service = setup({ sets: { NestedAppAuth: true } });
      await service.start();
      naa.acquireTokenPopup.and.rejectWith({ errorCode: 'user_canceled' });
      expect(await service.signInWithMicrosoft()).toEqual({ screen: 'sign-in', message: MICROSOFT_CANCELLED_MESSAGE });
      expect(fake.calls.dialogsOpened).toBe(0);
    });

    it('NAA failing for another reason → the Office dialog', async () => {
      const service = setup({ sets: { NestedAppAuth: true } });
      await service.start();
      naa.acquireTokenPopup.and.rejectWith({ errorCode: 'nested_app_auth_bridge_disabled' });
      const outcome = service.signInWithMicrosoft();
      await settle();
      expect(fake.calls.dialogsOpened).toBe(1);
      fake.send({ source: AUTH_DIALOG_SOURCE, status: 'ok', accessToken: 'dialog-token' }, window.location.origin);
      (await request(AZURE, 'POST')).flush(o3().authOk);
      (await request(CONTEXT)).flush(o3().contextAll);
      expect(await outcome).toEqual({ screen: 'home' });
    });

    it('without NAA: the Office dialog on this app\'s /outlook-addin/auth-dialog, the token only through messageParent', async () => {
      const service = setup({ sets: {} });
      await service.start();
      const outcome = service.signInWithMicrosoft();
      await settle();
      expect(fake.calls.dialogUrl).toBe(new URL('outlook-addin/auth-dialog', document.baseURI).href);
      expect(fake.calls.dialogUrl).not.toContain('token');
      fake.send({ source: AUTH_DIALOG_SOURCE, status: 'ok', accessToken: 'dialog-token' }, window.location.origin);
      const exchange = await request(AZURE, 'POST');
      expect(exchange.request.body).toEqual({ accessToken: 'dialog-token' });
      exchange.flush(o3().authOk);
      (await request(CONTEXT)).flush(o3().contextNone);
      expect(await outcome).toEqual({ screen: 'home' });
      expect(naa.acquireTokenPopup).not.toHaveBeenCalled();
    });

    it('a closed dialog → "cancelled"; a dialog error → its message', async () => {
      const service = setup({ sets: {} });
      await service.start();
      const closed = service.signInWithMicrosoft();
      await settle();
      fake.event(12006);
      expect(await closed).toEqual({ screen: 'sign-in', message: MICROSOFT_CANCELLED_MESSAGE });
      const failed = service.signInWithMicrosoft();
      await settle();
      fake.send({ source: AUTH_DIALOG_SOURCE, status: 'error', message: 'Microsoft said no.' }, window.location.origin);
      expect(await failed).toEqual({ screen: 'sign-in', message: 'Microsoft said no.' });
    });

    it('outside Office it says Microsoft sign-in works inside Outlook', async () => {
      const service = setup({ host: null });
      await service.start();
      expect(await service.signInWithMicrosoft()).toEqual({ screen: 'sign-in', message: MICROSOFT_ONLY_IN_OUTLOOK_MESSAGE });
    });
  });

  it('"Use a KUmmand Center account": the existing local sign-in, then the context', async () => {
    const service = setup({ sets: {} });
    await service.start();
    const outcome = service.signInWithAccount('someone@ku.ac.ae', 'secret');
    const login = await request(LOGIN, 'POST');
    expect(login.request.body).toEqual({ email: 'someone@ku.ac.ae', password: 'secret' });
    login.flush(o3().authOk);
    (await request(CONTEXT)).flush(o3().contextAll);
    expect(await outcome).toEqual({ screen: 'home' });
  });

  it('a refused local sign-in shows the server\'s reason on the form and no toast', async () => {
    const service = setup({ sets: {} });
    await service.start();
    const outcome = service.signInWithAccount('someone@ku.ac.ae', 'wrong');
    (await request(LOGIN, 'POST')).flush({ success: false, message: 'Invalid credentials.' }, { status: 401, statusText: 'Unauthorized' });
    expect(await outcome).toEqual({ screen: 'sign-in', message: 'Invalid credentials.' });
    await settle();
    expect(toast.error).not.toHaveBeenCalled();
  });

  it('sign out uses the existing logout, clears the context, and the next start does not sign straight back in', async () => {
    localStorage.setItem('access_token', sessionToken());
    const service = setup({ sets: { NestedAppAuth: true } });
    const first = service.start();
    (await request(CONTEXT)).flush(o3().contextAll);
    await first;
    service.signOut();
    expect(service.context()).toBeNull();
    (await request(`${API}/auth/logout`, 'POST')).flush({});
    expect(localStorage.getItem('access_token')).toBeNull();
    naa.acquireTokenSilent.and.resolveTo({ accessToken: 'naa-silent' } as never);
    expect(await service.start()).toEqual({ screen: 'sign-in' });
    expect(naa.acquireTokenSilent).not.toHaveBeenCalled();
  });
});
