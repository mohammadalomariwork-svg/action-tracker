import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { of } from 'rxjs';
import { catchError, map } from 'rxjs/operators';
import { showErrorHere } from '../../core/http/server-reason';
import { WorkspaceService } from './services/workspace.service';

/**
 * WO-2026-16 SW-2b — `/workspaces/new` makes a top-level workspace, which only the Admin and PMO Head roles may:
 * the server's `canCreateTopLevelWorkspace` decides (beside `Workspaces.Create`, checked by `permissionGuard`).
 */
export const topLevelWorkspaceGuard: CanActivateFn = () => {
  const router = inject(Router);
  const refused = router.createUrlTree(['/access-denied'], { queryParams: { reason: 'insufficient-permissions' } });
  return inject(WorkspaceService).getSummary().pipe(
    map(res => (res.data?.canCreateTopLevelWorkspace === true ? true : refused)),
    catchError(err => { showErrorHere(err); return of(refused); }),
  );
};
