import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { environment } from '../../../environments/environment';
import { officeReadyGuard } from './guards/office-ready.guard';
import { OutlookAddinContext } from './models/outlook-addin.models';
import { OUTLOOK_ADDIN_ROUTES, convertGuard } from './outlook-addin.routes';
import { AddinConvertComponent } from './screens/addin-convert.component';
import { AddinFormState } from './services/addin-form-state.service';
import { ADDIN_MAIL_SAMPLES } from './services/addin-mail-mode';
import { AddinMailboxStore } from './services/addin-mailbox.store';
import { OutlookMailService } from './services/outlook-mail.service';
import { fakeMailbox, readMessage } from './testing/fake-mailbox';
import { o4 } from './testing/o4-fixtures';
import { AddinSessionService } from './services/addin-session.service';
import { OFFICE_JS_LOADER } from './services/office-host.service';
import { OfficeGlobal, OfficeMailItem } from './services/office-js.types';
import { o3 } from './testing/o3-fixtures';
import { forgetRememberedWorkspaces, ok } from './testing/o5-backend';
import { o5 } from './testing/o5-fixtures';
import { f6 } from '../../shared/testing/f6-fixtures';

describe('Outlook add-in routes (WO-2026-13 O-3 / O-4)', () => {
  it('the app has one top-level, lazy /outlook-addin group, outside the shell and its sign-in guard', async () => {
    const entries = routes.filter(r => r.path === 'outlook-addin');
    expect(entries.length).toBe(1);
    const entry = entries[0];
    expect(entry.component).toBeUndefined();
    expect(entry.canActivate).toBeUndefined();
    expect(entry.children).toBeUndefined();
    expect(await entry.loadChildren!()).toBe(OUTLOOK_ADDIN_ROUTES);
    // Before the catch-all, so it is reachable.
    expect(routes.indexOf(entry)).toBeLessThan(routes.findIndex(r => r.path === '**'));
  });

  it('every pane route waits for Office.js', () => {
    expect(OUTLOOK_ADDIN_ROUTES.map(r => r.path)).toEqual(['auth-dialog', '']);
    for (const route of OUTLOOK_ADDIN_ROUTES) expect(route.canActivate).toContain(officeReadyGuard);
    expect(OUTLOOK_ADDIN_ROUTES[1].children!.map(r => r.path)).toEqual([
      '', 'sign-in', 'home', 'convert/action-item', 'convert/project-item', 'convert/project', 'no-access', 'open-from-outlook', '**',
    ]);
    // O-4: the e-mail, the store and the form state belong to the pane's route (one per pane, in its lazy chunk).
    const providers = OUTLOOK_ADDIN_ROUTES[1].providers as unknown[];
    expect(providers).toContain(AddinMailboxStore);
    expect(providers).toContain(AddinFormState);
    expect(providers.some(p => (p as { provide?: unknown }).provide === OutlookMailService)).toBeTrue();
    for (const route of OUTLOOK_ADDIN_ROUTES[1].children!.filter(r => r.path?.startsWith('convert/'))) {
      expect(route.canActivate).toContain(convertGuard);
      expect(route.component).toBe(AddinConvertComponent);
      expect(route.data!['kind']).toBe(route.path!.slice('convert/'.length));
    }
  });

  describe('home and the convert forms, through the route tree', () => {
    let context: ReturnType<typeof signal<OutlookAddinContext | null>>;
    let selected: OfficeMailItem | null;

    beforeEach(() => {
      forgetRememberedWorkspaces();
      delete (window as unknown as { Office?: unknown }).Office;
      context = signal<OutlookAddinContext | null>(null);
      selected = readMessage();
      TestBed.configureTestingModule({
        providers: [
          provideRouter([{ path: 'outlook-addin', children: OUTLOOK_ADDIN_ROUTES }]),
          provideHttpClient(),
          provideHttpClientTesting(),
          { provide: ADDIN_MAIL_SAMPLES, useValue: false },
          {
            provide: OFFICE_JS_LOADER,
            useValue: () => {
              (window as unknown as { Office?: OfficeGlobal }).Office = fakeMailbox({ item: selected }).office;
              return Promise.resolve();
            },
          },
          {
            provide: AddinSessionService,
            useValue: { context, start: () => new Promise(() => {}), signOut: () => {} },
          },
        ],
      });
    });

    afterEach(() => {
      TestBed.inject(HttpTestingController).verify();
      forgetRememberedWorkspaces();
      delete (window as unknown as { Office?: unknown }).Office;
    });

    const LINKS = `${environment.apiUrl}/outlook-addin/links`;

    async function home(harness: RouterTestingHarness): Promise<void> {
      await harness.navigateByUrl('/outlook-addin/home');
      await harness.fixture.whenStable();
      TestBed.inject(HttpTestingController).expectOne(r => r.url === LINKS).flush(o4().linksNone);
      harness.detectChanges();
    }

    /** O-5: a form's own first requests — its workspace targets, and the project form's org units. */
    async function answerForm(harness: RouterTestingHarness): Promise<void> {
      await harness.fixture.whenStable();
      const http = TestBed.inject(HttpTestingController);
      for (const req of http.match(r => r.url.endsWith('/outlook-addin/targets/workspaces'))) {
        req.flush(req.request.params.get('for') === 'project' ? o5().workspacesProject : o5().workspacesItem);
      }
      for (const req of http.match(r => r.url.endsWith('/projects/org-unit-options'))) req.flush(ok(f6().orgUnits));
      harness.detectChanges();
    }

    it('home without a loaded context goes back to the start', async () => {
      const harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/outlook-addin/home');
      expect(TestBed.inject(Router).url).toBe('/outlook-addin');
    });

    it('home with one reads the selected e-mail from Outlook', async () => {
      context.set(o3().contextAll.data);
      const harness = await RouterTestingHarness.create();
      await home(harness);
      expect(TestBed.inject(Router).url).toBe('/outlook-addin/home');
      expect(harness.routeNativeElement?.querySelector('#addin-mail-subject')?.textContent).toContain('RE: Budget <draft>');
    });

    it('a form opens when the context allows its path and an e-mail is shown', async () => {
      context.set(o3().contextAll.data);
      const harness = await RouterTestingHarness.create();
      await home(harness);
      await harness.navigateByUrl('/outlook-addin/convert/project');
      expect(TestBed.inject(Router).url).toBe('/outlook-addin/convert/project');
      expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toContain('Create project');
      await answerForm(harness);
      expect(harness.routeNativeElement?.querySelector('app-addin-project-form')).not.toBeNull();
    });

    it('a form the context does not allow goes home', async () => {
      context.set(o3().contextItemOnly.data);
      const harness = await RouterTestingHarness.create();
      await home(harness);
      for (const refused of ['project', 'project-item']) {
        await harness.navigateByUrl('/outlook-addin/convert/action-item');
        expect(TestBed.inject(Router).url).toBe('/outlook-addin/convert/action-item');
        await answerForm(harness);
        await harness.navigateByUrl(`/outlook-addin/convert/${refused}`);
        expect(TestBed.inject(Router).url).withContext(refused).toBe('/outlook-addin/home');
        await harness.fixture.whenStable();
        TestBed.inject(HttpTestingController).expectOne(r => r.url === LINKS).flush(o4().linksNone);
      }
    });

    it('a form without a usable e-mail goes home', async () => {
      context.set(o3().contextAll.data);
      selected = readMessage({ itemClass: 'IPM.Schedule.Meeting.Request' });
      const harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/outlook-addin/home');
      await harness.fixture.whenStable();
      await harness.navigateByUrl('/outlook-addin/convert/action-item');
      expect(TestBed.inject(Router).url).toBe('/outlook-addin/home');
    });
  });
});
