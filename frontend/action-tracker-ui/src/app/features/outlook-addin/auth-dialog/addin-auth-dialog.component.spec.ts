import { TestBed } from '@angular/core/testing';
import { MsalService } from '@azure/msal-angular';
import { environment } from '../../../../environments/environment';
import { AUTH_DIALOG_SOURCE } from '../models/outlook-addin.models';
import { OfficeHostService } from '../services/office-host.service';
import { AddinAuthDialogComponent, DIALOG_FAILED_MESSAGE } from './addin-auth-dialog.component';

describe('AddinAuthDialogComponent (WO-2026-13 O-3)', () => {
  let instance: jasmine.SpyObj<{ handleRedirectPromise: () => Promise<unknown>; loginRedirect: (r: unknown) => Promise<void> }>;
  let office: { dialogAvailable: jasmine.Spy; messageParent: jasmine.Spy };

  async function open(dialog = true) {
    instance = jasmine.createSpyObj('instance', ['handleRedirectPromise', 'loginRedirect']);
    instance.loginRedirect.and.resolveTo();
    office = { dialogAvailable: jasmine.createSpy().and.returnValue(dialog), messageParent: jasmine.createSpy() };
    TestBed.configureTestingModule({
      providers: [
        { provide: MsalService, useValue: { instance } },
        { provide: OfficeHostService, useValue: office },
      ],
    });
  }

  async function render() {
    const f = TestBed.createComponent(AddinAuthDialogComponent);
    f.detectChanges();
    await f.whenStable();
    await new Promise(r => setTimeout(r));
    f.detectChanges();
    return f;
  }

  it('back from Microsoft: hands the token to the pane through messageParent, nothing else', async () => {
    await open();
    instance.handleRedirectPromise.and.resolveTo({ accessToken: 'dialog-token' });
    await render();
    expect(office.messageParent).toHaveBeenCalledOnceWith({ source: AUTH_DIALOG_SOURCE, status: 'ok', accessToken: 'dialog-token' });
    expect(instance.loginRedirect).not.toHaveBeenCalled();
  });

  it('first visit: the web app\'s Microsoft sign-in, back to this page, with the web app\'s scope', async () => {
    await open();
    instance.handleRedirectPromise.and.resolveTo(null);
    await render();
    expect(instance.loginRedirect).toHaveBeenCalledOnceWith({
      scopes: environment.msalScopes,
      redirectUri: new URL('outlook-addin/auth-dialog', document.baseURI).href,
      prompt: 'select_account',
    });
    expect(office.messageParent).not.toHaveBeenCalled();
  });

  it('a failure: says so here and tells the pane, without the error\'s text', async () => {
    await open();
    instance.handleRedirectPromise.and.rejectWith(new Error('AADSTS50011: secret detail'));
    const f = await render();
    expect((f.nativeElement as HTMLElement).querySelector('#addin-dialog-problem')?.textContent).toContain(DIALOG_FAILED_MESSAGE);
    expect(office.messageParent).toHaveBeenCalledOnceWith({ source: AUTH_DIALOG_SOURCE, status: 'error', message: DIALOG_FAILED_MESSAGE });
  });

  it('opened outside the Office dialog: does nothing but say where it belongs', async () => {
    await open(false);
    const f = await render();
    expect((f.nativeElement as HTMLElement).querySelector('#addin-dialog-problem')?.textContent).toContain('opens from the KUmmand Center add-in');
    expect(instance.handleRedirectPromise).not.toHaveBeenCalled();
    expect(office.messageParent).not.toHaveBeenCalled();
  });
});
