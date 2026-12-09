import { Injectable, inject, signal } from '@angular/core';
import { Observable, catchError, map, of } from 'rxjs';

import { showErrorHere } from '../../../core/http/server-reason';
import { DashboardSummary, UserGroupSummary } from '../../../models/dashboard-admin.model';
import { PersonOption } from '../../../models/project-people.model';
import { DashboardAdminService, UserGroupService } from '../../../services/dashboard-admin.service';
import { WidgetCatalogItem } from '../../../models/dashboard-admin.model';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { RoleManagementService } from '../../roles/services/role-management.service';
import { UserManagementService } from '../../user-management/services/user-management.service';
import { WorkspaceService } from '../../workspaces/services/workspace.service';

/** Why a picker is read-only for this administrator (owner decision 4: the existing routes, each with its permission). */
export const LOOKUP_NOTES = {
  roles: 'Choosing roles needs the Roles.View permission.',
  users: 'Choosing users needs the UserManagement.View permission.',
  groups: 'The groups could not be loaded.',
  workspaces: 'The workspaces could not be loaded.',
  dashboards: 'The dashboards could not be loaded.',
} as const;

/**
 * The lists the builder's pickers choose from (WO-2026-11 D-4), loaded once per builder: roles from
 * `GET /api/roles` (Roles.View — the ids the assignments need), users by search from `GET /api/users`
 * (UserManagement.View; active ones only, as the server accepts), groups from `GET /api/admin/user-groups`
 * (DashboardManagement.View) and workspaces from `GET /api/workspaces` (any signed-in user: exactly the
 * workspaces the server lets this administrator link — archived ones left out) and, for the drill targets (WO-2026-12
 * F-8), every dashboard from `GET /api/admin/dashboards?includeDeleted=true` (DashboardManagement.View, the builder's
 * own permission; deleted ones only name a stored target). A list whose permission is missing is never requested; its
 * picker is read-only with the reason.
 */
@Injectable()
export class BuilderLookups {
  private readonly permissions = inject(PermissionStateService);
  private readonly roleApi = inject(RoleManagementService);
  private readonly userApi = inject(UserManagementService);
  private readonly groupApi = inject(UserGroupService);
  private readonly workspaceApi = inject(WorkspaceService);
  private readonly dashboardApi = inject(DashboardAdminService);

  readonly canListRoles = this.permissions.hasPermission('Roles', 'View');
  readonly canSearchUsers = this.permissions.hasPermission('UserManagement', 'View');

  /** null = not available (see the notes). */
  readonly roles      = signal<PersonOption[] | null>(null);
  readonly groups     = signal<PersonOption[] | null>(null);
  readonly groupList  = signal<UserGroupSummary[]>([]);
  readonly workspaces = signal<PersonOption[] | null>(null);
  readonly catalog    = signal<WidgetCatalogItem[] | null>(null);
  readonly catalogFailed = signal<string | null>(null);
  /** Every dashboard, deleted ones included; null = could not be loaded (or not yet). */
  readonly dashboards = signal<DashboardSummary[] | null>(null);

  load(): void {
    if (this.canListRoles) {
      this.roleApi.getAllRoles().pipe(catchError(err => { showErrorHere(err); return of(null); })).subscribe(list =>
        this.roles.set(list ? list.map(r => ({ userId: r.id, fullName: r.name })).sort(byName) : null));
    }
    this.reloadGroups();
    this.workspaceApi.getWorkspaces().pipe(catchError(err => { showErrorHere(err); return of(null); })).subscribe(res =>
      this.workspaces.set(res?.data
        ? res.data.filter(w => w.isActive).map(w => ({ userId: w.id, fullName: w.title, orgUnitName: w.organizationUnit || null })).sort(byName)
        : null));
    this.dashboardApi.list(true).pipe(catchError(err => { showErrorHere(err); return of(null); })).subscribe(list =>
      this.dashboards.set(list));
    this.dashboardApi.catalog().subscribe({
      next: list => this.catalog.set(list),
      error: err => this.catalogFailed.set(showErrorHere(err) ?? 'The widget catalogue could not be loaded.'),
    });
  }

  reloadGroups(): void {
    this.groupApi.list().pipe(catchError(err => { showErrorHere(err); return of(null); })).subscribe(list => {
      this.groupList.set(list ?? []);
      this.groups.set(list
        ? list.map(g => ({ userId: g.id, fullName: g.name, orgUnitName: `${g.activeMemberCount} active member${g.activeMemberCount === 1 ? '' : 's'}` })).sort(byName)
        : null);
    });
  }

  /** Active users by name or e-mail; null when this administrator may not search users. */
  readonly searchUsers: ((term: string) => Observable<PersonOption[]>) | null = this.canSearchUsers
    ? term => this.userApi.getUsers(1, 20, term).pipe(map(r => (r?.users ?? [])
        .filter(u => u.isActive)
        .map(u => ({ userId: u.id, fullName: u.fullName || u.userName, email: u.email, orgUnitName: u.orgUnitName ?? null }))))
    : null;
}

const byName = (a: PersonOption, b: PersonOption) => a.fullName.localeCompare(b.fullName, undefined, { sensitivity: 'base' });
