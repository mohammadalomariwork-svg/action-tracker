import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { officeReadyGuard } from './guards/office-ready.guard';
import { OutlookAddinContext } from './models/outlook-addin.models';
import { OUTLOOK_ADDIN_ROUTES } from './outlook-addin.routes';
import { AddinSessionService } from './services/addin-session.service';
import { OFFICE_JS_LOADER } from './services/office-host.service';
import { OfficeGlobal } from './services/office-js.types';
import { fakeOffice } from './testing/fake-office';
import { o3 } from './testing/o3-fixtures';

describe('Outlook add-in routes (WO-2026-13 O-3)', () => {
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
    expect(OUTLOOK_ADDIN_ROUTES[1].children!.map(r => r.path)).toEqual(['', 'sign-in', 'home', 'no-access', 'open-from-outlook', '**']);
  });

  describe('home', () => {
    let context: ReturnType<typeof signal<OutlookAddinContext | null>>;

    beforeEach(() => {
      delete (window as unknown as { Office?: unknown }).Office;
      context = signal<OutlookAddinContext | null>(null);
      TestBed.configureTestingModule({
        providers: [
          provideRouter([{ path: 'outlook-addin', children: OUTLOOK_ADDIN_ROUTES }]),
          {
            provide: OFFICE_JS_LOADER,
            useValue: () => {
              (window as unknown as { Office?: OfficeGlobal }).Office = fakeOffice({ theme: '#ffffff' }).office;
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

    afterEach(() => delete (window as unknown as { Office?: unknown }).Office);

    it('without a loaded context goes back to the start', async () => {
      const harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/outlook-addin/home');
      expect(TestBed.inject(Router).url).toBe('/outlook-addin');
    });

    it('with one, opens', async () => {
      context.set(o3().contextAll.data);
      const harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/outlook-addin/home');
      expect(TestBed.inject(Router).url).toBe('/outlook-addin/home');
      expect(harness.routeNativeElement?.querySelector('#addin-home-user')?.textContent).toContain('Mariam Pane');
    });
  });
});
