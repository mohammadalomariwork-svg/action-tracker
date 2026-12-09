import { DOCUMENT } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot, convertToParamMap } from '@angular/router';
import { OfficeHostState } from '../models/outlook-addin.models';
import { OUTLOOK_ADDIN_ROUTES } from '../outlook-addin.routes';
import { AddinShellComponent } from '../shell/addin-shell.component';
import {
  ADDIN_MAIL_SAMPLES,
  MAIL_SAMPLES_STORAGE_KEY,
  mailSamplesGuard,
  mailSamplesRequested,
  provideOutlookMail,
} from './addin-mail-mode';
import { ADDIN_PRODUCTION_BUILD } from './addin-session.service';
import { FakeOutlookMailService } from './fake-outlook-mail.service';
import { OfficeHostService } from './office-host.service';
import { OfficeOutlookMailService, OutlookMailService } from './outlook-mail.service';

function fakeDoc(search: string, store: Map<string, string>): Document {
  const sessionStorage = {
    getItem: (k: string) => store.get(k) ?? null,
    setItem: (k: string, v: string) => void store.set(k, v),
    removeItem: (k: string) => void store.delete(k),
  };
  return { defaultView: { location: { search }, sessionStorage } } as unknown as Document;
}

describe('Sample e-mails of a development build (WO-2026-13 O-4)', () => {
  it('a production build never uses them, whatever the address says', () => {
    const store = new Map<string, string>([[MAIL_SAMPLES_STORAGE_KEY, '1']]);
    expect(mailSamplesRequested(fakeDoc('?mock=1', store), true)).toBeFalse();
  });

  it('a development build: ?mock=1 asks for them and the tab keeps it; ?mock=0 forgets it', () => {
    const store = new Map<string, string>();
    expect(mailSamplesRequested(fakeDoc('', store), false)).toBeFalse();
    expect(mailSamplesRequested(fakeDoc('?mock=1', store), false)).toBeTrue();
    expect(mailSamplesRequested(fakeDoc('', store), false)).toBeTrue();
    expect(mailSamplesRequested(fakeDoc('?x=1&mock=0', store), false)).toBeFalse();
    expect(store.has(MAIL_SAMPLES_STORAGE_KEY)).toBeFalse();
    expect(mailSamplesRequested(fakeDoc('?mock=yes', store), false)).toBeFalse();
  });

  describe('mailSamplesGuard (a deep link is redirected before the pane\'s services are made)', () => {
    function runGuard(production: boolean, query: Record<string, string>, store: Map<string, string>, address = ''): boolean {
      TestBed.configureTestingModule({
        providers: [
          { provide: ADDIN_PRODUCTION_BUILD, useValue: production },
          { provide: DOCUMENT, useValue: fakeDoc(address, store) },
        ],
      });
      const route = { queryParamMap: convertToParamMap(query) } as ActivatedRouteSnapshot;
      return TestBed.runInInjectionContext(() => mailSamplesGuard(route, {} as RouterStateSnapshot)) as boolean;
    }

    it('records ?mock=1 and ?mock=0 of the navigation itself, whatever the address shows by then', () => {
      const store = new Map<string, string>();
      expect(runGuard(false, { mock: '1' }, store, '')).toBeTrue();
      expect(store.get(MAIL_SAMPLES_STORAGE_KEY)).toBe('1');
      TestBed.resetTestingModule();
      expect(runGuard(false, { mock: '0' }, store, '?mock=1')).toBeTrue();
      expect(store.has(MAIL_SAMPLES_STORAGE_KEY)).toBeFalse();
    });

    it('any other value changes nothing; a production build records nothing', () => {
      const store = new Map<string, string>([[MAIL_SAMPLES_STORAGE_KEY, '1']]);
      expect(runGuard(false, { mock: 'yes' }, store)).toBeTrue();
      expect(store.get(MAIL_SAMPLES_STORAGE_KEY)).toBe('1');
      TestBed.resetTestingModule();
      const empty = new Map<string, string>();
      expect(runGuard(true, { mock: '1' }, empty)).toBeTrue();
      expect(empty.size).toBe(0);
    });

    it('is on the pane\'s route, before Office is loaded', () => {
      const shell = OUTLOOK_ADDIN_ROUTES.find(r => r.component === AddinShellComponent);
      expect(shell?.canActivate?.[0]).toBe(mailSamplesGuard);
    });
  });

  describe('the pane\'s OutlookMailService', () => {
    function pick(samples: boolean, state: OfficeHostState): OutlookMailService {
      TestBed.configureTestingModule({
        providers: [
          ...provideOutlookMail(),
          { provide: ADDIN_MAIL_SAMPLES, useValue: samples },
          { provide: OfficeHostService, useValue: { state: () => state, ready: () => Promise.resolve(state), office: () => null } },
        ],
      });
      return TestBed.inject(OutlookMailService);
    }

    it('samples asked for, outside Outlook: the fake', () => {
      const mail = pick(true, 'outside');
      expect(mail).toEqual(jasmine.any(FakeOutlookMailService));
      expect(mail.isSample).toBeTrue();
    });

    it('inside Outlook the real e-mail, even with samples asked for', () => {
      expect(pick(true, 'outlook')).toEqual(jasmine.any(OfficeOutlookMailService));
    });

    it('not asked for: Office.js', () => {
      const mail = pick(false, 'outside');
      expect(mail).toEqual(jasmine.any(OfficeOutlookMailService));
      expect(mail.isSample).toBeFalse();
    });
  });
});
