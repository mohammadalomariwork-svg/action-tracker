import { DOCUMENT } from '@angular/common';
import { InjectionToken, Provider, inject } from '@angular/core';
import { CanActivateFn } from '@angular/router';
import { ADDIN_PRODUCTION_BUILD } from './addin-session.service';
import { FakeOutlookMailService } from './fake-outlook-mail.service';
import { OfficeHostService } from './office-host.service';
import { OfficeOutlookMailService, OutlookMailService } from './outlook-mail.service';

/** The tab's note that sample e-mails were asked for (`sessionStorage`, development builds only). */
export const MAIL_SAMPLES_STORAGE_KEY = 'ku-addin-mail-samples';

/**
 * WO-2026-13 O-4: whether this tab asked for the sample e-mails — `?mock=1` in the address of a **development** build
 * (kept for the tab, so a reload or the pane's own navigation keeps it; `?mock=0` forgets it). A production build never
 * uses them, whatever the address says.
 */
export const ADDIN_MAIL_SAMPLES = new InjectionToken<boolean>('ADDIN_MAIL_SAMPLES', {
  providedIn: 'root',
  factory: () => mailSamplesRequested(inject(DOCUMENT), inject(ADDIN_PRODUCTION_BUILD)),
});

export function mailSamplesRequested(doc: Document, production: boolean): boolean {
  if (production) return false;
  const win = doc.defaultView;
  const asked = new URLSearchParams(win?.location.search ?? '').get('mock');
  rememberMailSamplesChoice(asked, doc);
  try {
    return win?.sessionStorage.getItem(MAIL_SAMPLES_STORAGE_KEY) === '1';
  } catch {
    return asked === '1';
  }
}

/** Keeps `mock=1` for the tab, forgets it on `mock=0`; any other value changes nothing. */
export function rememberMailSamplesChoice(asked: string | null, doc: Document): void {
  const win = doc.defaultView;
  try {
    if (asked === '1') win?.sessionStorage.setItem(MAIL_SAMPLES_STORAGE_KEY, '1');
    else if (asked === '0') win?.sessionStorage.removeItem(MAIL_SAMPLES_STORAGE_KEY);
  } catch {
    // No session storage: only an address read by {@link mailSamplesRequested} itself counts.
  }
}

/**
 * On the pane's route, first: records `?mock=` of the navigation that opens the pane. A deep link (`/outlook-addin/home?mock=1`)
 * is redirected to sign-in before the pane's services are made, and the redirect drops the query — read here, from the
 * navigation itself, it is not lost. Nothing in a production build.
 */
export const mailSamplesGuard: CanActivateFn = route => {
  if (!inject(ADDIN_PRODUCTION_BUILD)) rememberMailSamplesChoice(route.queryParamMap.get('mock'), inject(DOCUMENT));
  return true;
};

/**
 * The pane's {@link OutlookMailService}: the samples when asked for and the pane is not inside Outlook, else Office.js.
 * Provided on the pane's route, so both stay in its lazy chunk.
 */
export function provideOutlookMail(): Provider[] {
  return [
    OfficeOutlookMailService,
    FakeOutlookMailService,
    {
      provide: OutlookMailService,
      useFactory: () =>
        inject(ADDIN_MAIL_SAMPLES) && inject(OfficeHostService).state() !== 'outlook'
          ? inject(FakeOutlookMailService)
          : inject(OfficeOutlookMailService),
    },
  ];
}
