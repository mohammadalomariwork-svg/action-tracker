import { DOCUMENT } from '@angular/common';
import { inject } from '@angular/core';
import { CanActivateFn } from '@angular/router';
import { ThemeService } from '../../../services/theme.service';
import { themeForOffice } from '../services/addin-theme';
import { OfficeHostService } from '../services/office-host.service';

/**
 * WO-2026-13 O-3: every pane route waits here until Office.js has been loaded from Microsoft's CDN and reported ready
 * (or failed to), so no pane code touches an Office API before it exists. Office.js is loaded by this guard only —
 * the rest of the app never loads it. Also shows the app in Office's light or dark theme, without saving it.
 * Always lets the route open: the screens say what went wrong.
 */
export const officeReadyGuard: CanActivateFn = async () => {
  const office = inject(OfficeHostService);
  const theme = inject(ThemeService);
  const win = inject(DOCUMENT).defaultView;
  await office.ready();
  const prefersDark = !!win?.matchMedia?.('(prefers-color-scheme: dark)').matches;
  theme.showWithoutSaving(themeForOffice(office.themeBackground(), prefersDark));
  return true;
};
