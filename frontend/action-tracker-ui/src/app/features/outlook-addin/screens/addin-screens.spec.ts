import { Component, Type, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AddinOutcome, OfficeHostState, OutlookAddinContext } from '../models/outlook-addin.models';
import { AddinNavigator } from '../services/addin-navigator.service';
import { AddinRouteLock } from '../services/addin-route-lock.service';
import { AddinSessionService, NO_ACCESS_MESSAGE } from '../services/addin-session.service';
import { FakeOutlookMailService } from '../services/fake-outlook-mail.service';
import { OfficeHostService } from '../services/office-host.service';
import { OutlookMailService } from '../services/outlook-mail.service';
import { AddinShellComponent } from '../shell/addin-shell.component';
import { o3 } from '../testing/o3-fixtures';
import { AddinNoAccessComponent } from './addin-no-access.component';
import { AddinOpenFromOutlookComponent } from './addin-open-from-outlook.component';
import { AddinSignInComponent } from './addin-sign-in.component';
import { AddinStartComponent } from './addin-start.component';

@Component({ standalone: true, template: '' })
class Blank {}

/** The screens' collaborators, as fakes. */
function fakes(opts: { microsoft?: boolean; context?: OutlookAddinContext | null; state?: OfficeHostState } = {}) {
  const nav = {
    message: signal<string | null>(null),
    retry: signal(false),
    go: jasmine.createSpy('go').and.callFake((o: AddinOutcome) => {
      nav.message.set(o.message ?? null);
      nav.retry.set(!!o.retry);
      return Promise.resolve(true);
    }),
    clear: jasmine.createSpy('clear').and.callFake(() => { nav.message.set(null); nav.retry.set(false); }),
  };
  const session = {
    context: signal<OutlookAddinContext | null>(opts.context ?? null),
    microsoftAvailable: () => opts.microsoft ?? true,
    start: jasmine.createSpy('start').and.resolveTo({ screen: 'home' } as AddinOutcome),
    signInWithMicrosoft: jasmine.createSpy('microsoft').and.resolveTo({ screen: 'home' } as AddinOutcome),
    signInWithAccount: jasmine.createSpy('account').and.resolveTo({ screen: 'home' } as AddinOutcome),
    signOut: jasmine.createSpy('signOut'),
  };
  const office = { state: signal<OfficeHostState | null>(opts.state ?? 'outlook') };
  const lock = { start: jasmine.createSpy('lockStart') };
  TestBed.configureTestingModule({
    providers: [
      provideRouter([{ path: '**', component: Blank }]),
      { provide: AddinNavigator, useValue: nav },
      { provide: AddinSessionService, useValue: session },
      { provide: OfficeHostService, useValue: office },
      { provide: AddinRouteLock, useValue: lock },
      FakeOutlookMailService,
      { provide: OutlookMailService, useValue: { isSample: false } },
    ],
  });
  return { nav, session, office, lock };
}

async function render<T>(type: Type<T>): Promise<ComponentFixture<T>> {
  const fixture = TestBed.createComponent(type);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  return fixture;
}

const q = (f: ComponentFixture<unknown>, sel: string) => (f.nativeElement as HTMLElement).querySelector(sel) as HTMLElement | null;

describe('Outlook add-in screens (WO-2026-13 O-3)', () => {
  describe('start', () => {
    it('runs the sign-in order once and moves to its screen', async () => {
      const { session, nav } = fakes();
      const f = await render(AddinStartComponent);
      expect(session.start).toHaveBeenCalledTimes(1);
      expect(nav.go).toHaveBeenCalledWith({ screen: 'home' });
      expect(q(f, 'h1')?.textContent).toContain('Opening KUmmand Center');
    });

    it('stays to say what went wrong, with Try again that runs it again', async () => {
      const { session, nav } = fakes();
      session.start.and.resolveTo({ screen: 'start', message: 'KUmmand Center could not be reached. Try again.', retry: true });
      const f = await render(AddinStartComponent);
      expect(q(f, '#addin-start-problem')?.textContent).toContain('could not be reached');
      expect(q(f, '#addin-start-problem')?.getAttribute('role')).toBe('alert');
      expect(document.activeElement).toBe(q(f, 'h1'));
      session.start.and.resolveTo({ screen: 'home' });
      q(f, '#addin-try-again')!.click();
      await f.whenStable();
      expect(nav.clear).toHaveBeenCalled();
      expect(session.start).toHaveBeenCalledTimes(2);
    });
  });

  describe('sign-in', () => {
    it('inside Outlook: "Sign in with Microsoft" first, the account form behind its toggle', async () => {
      const { session, nav } = fakes({ microsoft: true });
      const f = await render(AddinSignInComponent);
      expect(document.activeElement).toBe(q(f, 'h1'));
      expect(q(f, '#addin-sign-in-microsoft')).not.toBeNull();
      expect(q(f, '#addin-account-form')).toBeNull();
      const toggle = q(f, '#addin-use-account')!;
      expect(toggle.getAttribute('aria-expanded')).toBe('false');
      toggle.click();
      f.detectChanges();
      expect(toggle.getAttribute('aria-expanded')).toBe('true');
      expect(q(f, '#addin-account-form')).not.toBeNull();
      q(f, '#addin-sign-in-microsoft')!.click();
      await f.whenStable();
      expect(session.signInWithMicrosoft).toHaveBeenCalledTimes(1);
      expect(nav.go).toHaveBeenCalledWith({ screen: 'home' });
    });

    it('outside Office: the note and the open account form; empty fields are named, nothing is sent', async () => {
      const { session } = fakes({ microsoft: false });
      const f = await render(AddinSignInComponent);
      expect(q(f, '#addin-sign-in-microsoft')).toBeNull();
      expect(q(f, '#addin-outside-note')?.textContent).toContain('works inside Outlook');
      q(f, '#addin-account-submit')!.click();
      f.detectChanges();
      expect(q(f, '#addin-email-error')?.textContent).toContain('Enter your e-mail address.');
      expect(q(f, '#addin-password-error')?.textContent).toContain('Enter your password.');
      expect(q(f, '#addin-email')?.getAttribute('aria-invalid')).toBe('true');
      expect(q(f, '#addin-email')?.getAttribute('aria-describedby')).toBe('addin-email-error');
      expect(session.signInWithAccount).not.toHaveBeenCalled();
    });

    it('sends the account with the e-mail trimmed, and shows the reason when refused', async () => {
      const { session } = fakes({ microsoft: false });
      session.signInWithAccount.and.resolveTo({ screen: 'sign-in', message: 'Invalid credentials.' });
      const f = await render(AddinSignInComponent);
      const email = q(f, '#addin-email') as HTMLInputElement;
      const password = q(f, '#addin-password') as HTMLInputElement;
      email.value = '  someone@ku.ac.ae ';
      email.dispatchEvent(new Event('input'));
      password.value = 'secret';
      password.dispatchEvent(new Event('input'));
      q(f, '#addin-account-submit')!.click();
      await f.whenStable();
      f.detectChanges();
      expect(session.signInWithAccount).toHaveBeenCalledWith('someone@ku.ac.ae', 'secret');
      expect(q(f, '#addin-sign-in-message')?.textContent).toContain('Invalid credentials.');
      expect(q(f, '#addin-sign-in-message')?.getAttribute('role')).toBe('alert');
    });
  });

  // The home screen (O-4) has its own spec: addin-home.component.spec.ts.

  it('no access: the work order\'s sentence, and Sign out', async () => {
    const { session } = fakes();
    const f = await render(AddinNoAccessComponent);
    expect(q(f, '#addin-no-access-text')?.textContent?.trim()).toBe(NO_ACCESS_MESSAGE);
    expect(NO_ACCESS_MESSAGE).toBe(
      'You do not have access to the Outlook add-in. Ask your administrator for the OutlookAddin permission.');
    q(f, '#addin-no-access-sign-out')!.click();
    expect(session.signOut).toHaveBeenCalled();
  });

  it('open from Outlook: a sentence and a link to the web app, in a new tab', async () => {
    fakes();
    const f = await render(AddinOpenFromOutlookComponent);
    const link = q(f, '#addin-open-web-app') as HTMLAnchorElement;
    expect(link.href).toBe(new URL('.', document.baseURI).href);
    expect(link.target).toBe('_blank');
    expect(link.rel).toBe('noopener');
  });

  it('shell: starts the route lock; the footer names the user and signs out; no sample picker with the real e-mail', async () => {
    const { lock, session } = fakes();
    TestBed.overrideProvider(OutlookMailService, { useValue: { isSample: false } });
    const f = await render(AddinShellComponent);
    expect(lock.start).toHaveBeenCalled();
    expect(q(f, '#addin-sign-out')).toBeNull();
    expect(q(f, '#addin-sample-select')).toBeNull();
    session.context.set(o3().contextAll.data);
    f.detectChanges();
    expect(q(f, '#addin-signed-in-as')?.textContent).toContain('Mariam Pane');
    q(f, '#addin-sign-out')!.click();
    expect(session.signOut).toHaveBeenCalled();
  });

  it('shell with the sample e-mails (development, ?mock=1): the picker plays a new selection', async () => {
    fakes();
    TestBed.overrideProvider(OutlookMailService, { useFactory: () => TestBed.inject(FakeOutlookMailService) });
    const f = await render(AddinShellComponent);
    const fake = TestBed.inject(FakeOutlookMailService);
    const changes: number[] = [];
    await fake.watch(() => changes.push(1));
    const select = q(f, '#addin-sample-select') as HTMLSelectElement;
    expect(select).not.toBeNull();
    expect(q(f, 'label[for="addin-sample-select"]')?.textContent).toContain('development');
    expect(select.value).toBe('standard');
    select.value = 'protected';
    select.dispatchEvent(new Event('change'));
    expect(fake.selected()).toBe('protected');
    expect(changes).toEqual([1]);
  });
});
