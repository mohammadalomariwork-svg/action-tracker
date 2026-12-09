import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { ThemeService } from '../../../services/theme.service';
import { relativeLuminance, themeForOffice } from '../services/addin-theme';
import { OFFICE_JS_LOADER } from '../services/office-host.service';
import { OfficeGlobal } from '../services/office-js.types';
import { fakeOffice } from '../testing/fake-office';
import { officeReadyGuard } from './office-ready.guard';

describe('Office theme (WO-2026-13 O-3)', () => {
  it('relativeLuminance: #rgb and #rrggbb only', () => {
    expect(relativeLuminance('#ffffff')).toBeCloseTo(1, 5);
    expect(relativeLuminance('#000')).toBe(0);
    expect(relativeLuminance(' #262A33 ')).toBeCloseTo(0.0229, 3);
    expect(relativeLuminance('white')).toBeNull();
    expect(relativeLuminance('#12345')).toBeNull();
  });

  it('follows Office\'s background; without one, the system\'s preference', () => {
    expect(themeForOffice('#1f1f1f', false)).toBe('dark');
    expect(themeForOffice('#292929', false)).toBe('dark');
    expect(themeForOffice('#ffffff', true)).toBe('light');
    expect(themeForOffice('#f3f2f1', true)).toBe('light');
    expect(themeForOffice(null, true)).toBe('dark');
    expect(themeForOffice('not a colour', false)).toBe('light');
  });
});

describe('officeReadyGuard (WO-2026-13 O-3)', () => {
  const run = () => TestBed.runInInjectionContext(() =>
    officeReadyGuard({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot)) as Promise<boolean>;

  let saved: string | null;
  let shown: string | null;

  beforeEach(() => {
    saved = localStorage.getItem('ku-theme');
    shown = document.documentElement.getAttribute('data-theme');
    localStorage.setItem('ku-theme', 'light');
    delete (window as unknown as { Office?: unknown }).Office;
  });

  afterEach(() => {
    if (saved === null) localStorage.removeItem('ku-theme'); else localStorage.setItem('ku-theme', saved);
    if (shown === null) document.documentElement.removeAttribute('data-theme');
    else document.documentElement.setAttribute('data-theme', shown);
    delete (window as unknown as { Office?: unknown }).Office;
  });

  function configure(loader: () => Promise<void>) {
    TestBed.configureTestingModule({ providers: [{ provide: OFFICE_JS_LOADER, useValue: loader }] });
  }

  it('loads Office.js, shows Office\'s dark theme without saving it, and lets the route open', async () => {
    const fake = fakeOffice({ theme: '#1f1f1f' });
    const loader = jasmine.createSpy('loader').and.callFake(() => {
      (window as unknown as { Office?: OfficeGlobal }).Office = fake.office;
      return Promise.resolve();
    });
    configure(loader);
    expect(await run()).toBeTrue();
    expect(loader).toHaveBeenCalledTimes(1);
    expect(document.documentElement.getAttribute('data-theme')).toBe('dark');
    expect(localStorage.getItem('ku-theme')).toBe('light');
    expect(TestBed.inject(ThemeService).currentTheme$.value).toBe('dark');
    expect(await run()).toBeTrue();
    expect(loader).toHaveBeenCalledTimes(1);
  });

  it('lets the route open when Office.js cannot be loaded (the screen says so)', async () => {
    configure(() => Promise.reject(new Error('blocked')));
    expect(await run()).toBeTrue();
    expect(localStorage.getItem('ku-theme')).toBe('light');
  });
});
