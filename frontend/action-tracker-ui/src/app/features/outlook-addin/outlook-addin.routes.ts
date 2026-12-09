import { inject } from '@angular/core';
import { CanActivateFn, Router, Routes } from '@angular/router';
import { AddinAuthDialogComponent } from './auth-dialog/addin-auth-dialog.component';
import { officeReadyGuard } from './guards/office-ready.guard';
import { AddinHomeComponent } from './screens/addin-home.component';
import { AddinNoAccessComponent } from './screens/addin-no-access.component';
import { AddinOpenFromOutlookComponent } from './screens/addin-open-from-outlook.component';
import { AddinSignInComponent } from './screens/addin-sign-in.component';
import { AddinStartComponent } from './screens/addin-start.component';
import { ADDIN_BASE } from './services/addin-route-lock.service';
import { AddinSessionService } from './services/addin-session.service';
import { AddinShellComponent } from './shell/addin-shell.component';

/** Home needs a loaded context; without one the pane starts again. */
const signedInGuard: CanActivateFn = () =>
  inject(AddinSessionService).context() ? true : inject(Router).createUrlTree([ADDIN_BASE]);

/**
 * WO-2026-13 O-3: the Outlook add-in's task pane — a lazy route group of the existing app, rendered without its shell.
 * Every route waits for {@link officeReadyGuard}, which loads Office.js (pane routes only).
 *
 * - `/outlook-addin` — the start screen (the sign-in order), then `home`, `sign-in`, `no-access`, `open-from-outlook`
 * - `/outlook-addin/auth-dialog` — the page the Office dialog opens for Microsoft sign-in
 */
export const OUTLOOK_ADDIN_ROUTES: Routes = [
  { path: 'auth-dialog', canActivate: [officeReadyGuard], component: AddinAuthDialogComponent, title: 'KUmmand Center — sign in' },
  {
    path: '',
    canActivate: [officeReadyGuard],
    component: AddinShellComponent,
    title: 'KUmmand Center',
    children: [
      { path: '', pathMatch: 'full', component: AddinStartComponent },
      { path: 'sign-in', component: AddinSignInComponent },
      { path: 'home', canActivate: [signedInGuard], component: AddinHomeComponent },
      { path: 'no-access', component: AddinNoAccessComponent },
      { path: 'open-from-outlook', component: AddinOpenFromOutlookComponent },
      { path: '**', redirectTo: '' },
    ],
  },
];
