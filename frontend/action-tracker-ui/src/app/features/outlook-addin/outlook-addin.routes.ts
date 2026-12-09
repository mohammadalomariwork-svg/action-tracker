import { inject } from '@angular/core';
import { CanActivateFn, Router, Routes } from '@angular/router';
import { AddinAuthDialogComponent } from './auth-dialog/addin-auth-dialog.component';
import { officeReadyGuard } from './guards/office-ready.guard';
import { allowedConvertPaths } from './models/convert-paths';
import { ConvertKind } from './models/outlook-addin.models';
import { AddinConvertComponent } from './screens/addin-convert.component';
import { AddinHomeComponent } from './screens/addin-home.component';
import { AddinNoAccessComponent } from './screens/addin-no-access.component';
import { AddinOpenFromOutlookComponent } from './screens/addin-open-from-outlook.component';
import { AddinSignInComponent } from './screens/addin-sign-in.component';
import { AddinStartComponent } from './screens/addin-start.component';
import { AddinFormState } from './services/addin-form-state.service';
import { mailSamplesGuard, provideOutlookMail } from './services/addin-mail-mode';
import { AddinMailboxStore } from './services/addin-mailbox.store';
import { ADDIN_BASE } from './services/addin-route-lock.service';
import { AddinSessionService } from './services/addin-session.service';
import { AddinShellComponent } from './shell/addin-shell.component';

/** Home needs a loaded context; without one the pane starts again. */
const signedInGuard: CanActivateFn = () =>
  inject(AddinSessionService).context() ? true : inject(Router).createUrlTree([ADDIN_BASE]);

/**
 * O-4: a convert form opens only when `GET /context` allows its path and an e-mail that can be used is shown;
 * otherwise the pane goes home.
 */
export const convertGuard: CanActivateFn = route => {
  const kind = route.data['kind'] as ConvertKind;
  const allowed = allowedConvertPaths(inject(AddinSessionService).context()).some(p => p.kind === kind);
  return allowed && inject(AddinMailboxStore).email() ? true : inject(Router).createUrlTree([ADDIN_BASE, 'home']);
};

/**
 * WO-2026-13 O-3 / O-4: the Outlook add-in's task pane — a lazy route group of the existing app, rendered without its
 * shell. Every route waits for {@link officeReadyGuard}, which loads Office.js (pane routes only).
 *
 * - `/outlook-addin` — the start screen (the sign-in order), then `home`, `sign-in`, `no-access`, `open-from-outlook`
 * - `/outlook-addin/convert/action-item | project-item | project` — the convert forms (O-4 frame; O-5 fills them)
 * - `/outlook-addin/auth-dialog` — the page the Office dialog opens for Microsoft sign-in
 *
 * The e-mail (`OutlookMailService`), the pane's e-mail store and the form state are provided on the pane's route.
 */
export const OUTLOOK_ADDIN_ROUTES: Routes = [
  { path: 'auth-dialog', canActivate: [officeReadyGuard], component: AddinAuthDialogComponent, title: 'KUmmand Center — sign in' },
  {
    path: '',
    canActivate: [mailSamplesGuard, officeReadyGuard],
    component: AddinShellComponent,
    title: 'KUmmand Center',
    providers: [...provideOutlookMail(), AddinMailboxStore, AddinFormState],
    children: [
      { path: '', pathMatch: 'full', component: AddinStartComponent },
      { path: 'sign-in', component: AddinSignInComponent },
      { path: 'home', canActivate: [signedInGuard], component: AddinHomeComponent },
      ...(['action-item', 'project-item', 'project'] as ConvertKind[]).map(kind => ({
        path: `convert/${kind}`,
        canActivate: [signedInGuard, convertGuard],
        data: { kind },
        component: AddinConvertComponent,
      })),
      { path: 'no-access', component: AddinNoAccessComponent },
      { path: 'open-from-outlook', component: AddinOpenFromOutlookComponent },
      { path: '**', redirectTo: '' },
    ],
  },
];
