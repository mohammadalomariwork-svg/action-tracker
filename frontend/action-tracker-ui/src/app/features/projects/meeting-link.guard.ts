import { inject } from '@angular/core';
import { ActivatedRouteSnapshot, CanActivateFn, Router } from '@angular/router';
import { catchError, map, of } from 'rxjs';

import { showErrorHere } from '../../core/http/server-reason';
import { ProjectMeetingService } from '../../services/project-meeting.service';

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/**
 * WO-2026-14 MM-5: the server's meeting link (`ProjectMeetingRules.MeetingUrl`:
 * `/projects/{id}?view=meetings&meeting={meetingId}` — the import notification, the action item's
 * meeting) opens the meeting's review page once its minutes have been read (Ready for review or
 * Completed). A meeting still being read or failed stays on the project page's Meetings view, which
 * brings its row into sight (MM-4). One request, only when the address names a meeting; a meeting
 * that cannot be read (hidden, removed, made up) changes nothing and is not toasted.
 */
export const meetingLinkGuard: CanActivateFn = route => {
  const projectId = route.paramMap.get('id');
  const meetingId = route.queryParamMap.get('meeting');
  if (!projectId || !meetingId || !GUID.test(meetingId) || !GUID.test(projectId)) return true;
  const router = inject(Router);
  return inject(ProjectMeetingService).get(projectId, meetingId).pipe(
    map(res => {
      const status = res.data?.status;
      return status === 'readyForReview' || status === 'completed'
        ? router.createUrlTree(['/projects', projectId, 'meetings', meetingId])
        : true;
    }),
    catchError(err => {
      showErrorHere(err);
      return of(true);
    }),
  );
};

/**
 * The project page is reused while only its query changes: the guard runs again only when the
 * address names another meeting (or project) — never on a switch of view.
 */
export function meetingLinkChanged(from: ActivatedRouteSnapshot, to: ActivatedRouteSnapshot): boolean {
  return from.paramMap.get('id') !== to.paramMap.get('id')
    || from.queryParamMap.get('meeting') !== to.queryParamMap.get('meeting');
}
