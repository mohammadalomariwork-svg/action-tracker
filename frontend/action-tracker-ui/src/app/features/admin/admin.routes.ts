import { Routes } from '@angular/router';
import { adminGuard } from '../../core/guards/admin.guard';
import { permissionGuard } from '../../core/guards/permission-data.guard';
import { unsavedChangesGuard } from './dashboards/unsaved-changes.guard';

import { AdminPanelComponent }      from './components/admin-panel/admin-panel.component';
import { OrgChartListComponent }    from './components/org-chart/org-chart-list.component';
import { ObjectivesListComponent }  from './components/strategic-objectives/objectives-list.component';
import { KpiListComponent }         from './components/kpis/kpi-list.component';
import { KpiTargetsComponent }      from './components/kpis/kpi-targets.component';

export const ADMIN_ROUTES: Routes = [
  {
    path: '',
    component: AdminPanelComponent,
    canActivate: [adminGuard],
  },
  {
    path: 'org-chart',
    component: OrgChartListComponent,
    canActivate: [permissionGuard],
    data: { requiredArea: 'OrgChart', requiredAction: 'View' },
  },
  {
    path: 'objectives',
    component: ObjectivesListComponent,
    canActivate: [permissionGuard],
    data: { requiredArea: 'StrategicObjectives', requiredAction: 'View' },
  },
  {
    path: 'kpis',
    component: KpiListComponent,
    canActivate: [permissionGuard],
    data: { requiredArea: 'KPIs', requiredAction: 'View' },
  },
  {
    path: 'kpis/:kpiId/targets',
    component: KpiTargetsComponent,
    canActivate: [permissionGuard],
    data: { requiredArea: 'KPIs', requiredAction: 'View' },
  },
  {
    path: 'kpis/:kpiId/targets/:targetId/actuals',
    canActivate: [permissionGuard],
    data: { requiredArea: 'KpiActuals', requiredAction: 'View' },
    loadComponent: () =>
      import('./kpi-actuals/kpi-actuals-grid.component')
        .then(m => m.KpiActualsGridComponent),
  },
  {
    path: 'email-templates',
    canActivate: [adminGuard],
    loadComponent: () =>
      import('./email-templates/email-templates-page.component')
        .then(m => m.EmailTemplatesPageComponent),
  },
  {
    path: 'mail-server-config',
    canActivate: [permissionGuard],
    data: { requiredArea: 'MailServerConfig', requiredAction: 'View' },
    loadComponent: () =>
      import('./mail-server-config/mail-server-config.component')
        .then(m => m.MailServerConfigComponent),
  },
  {
    path: 'data-sync',
    canActivate: [permissionGuard],
    data: { requiredArea: 'DataSync', requiredAction: 'View' },
    loadComponent: () =>
      import('./data-sync/data-sync.component')
        .then(m => m.DataSyncComponent),
  },
  {
    // AI document parsing (WO-2026-14 MM-4): the ConverterAPI connection of MM-1
    path: 'document-ai',
    canActivate: [permissionGuard],
    data: { requiredArea: 'DocumentAi', requiredAction: 'View' },
    loadComponent: () =>
      import('./document-ai/document-ai-settings.component')
        .then(m => m.DocumentAiSettingsComponent),
  },
  {
    path: 'calendars',
    canActivate: [permissionGuard],
    data: { requiredArea: 'Calendars', requiredAction: 'View' },
    loadComponent: () =>
      import('./calendars/calendars.component')
        .then(m => m.CalendarsComponent),
  },
  {
    // Dashboards Management (WO-2026-11 D-4)
    path: 'dashboards',
    canActivate: [permissionGuard],
    data: { requiredArea: 'DashboardManagement', requiredAction: 'View' },
    loadComponent: () =>
      import('./dashboards/dashboards-list.component')
        .then(m => m.DashboardsListComponent),
  },
  {
    path: 'dashboards/:id',
    canActivate: [permissionGuard],
    canDeactivate: [unsavedChangesGuard],
    data: { requiredArea: 'DashboardManagement', requiredAction: 'View' },
    loadComponent: () =>
      import('./dashboards/dashboard-builder.component')
        .then(m => m.DashboardBuilderComponent),
  },
  {
    path: 'permissions/roles',
    canActivate: [permissionGuard],
    data: { requiredArea: 'PermissionsManagement', requiredAction: 'View' },
    loadComponent: () =>
      import('../permissions/pages/role-permissions/role-permissions-page.component')
        .then(m => m.RolePermissionsPageComponent),
  },
  {
    path: 'permissions/users',
    canActivate: [permissionGuard],
    data: { requiredArea: 'PermissionsManagement', requiredAction: 'View' },
    loadComponent: () =>
      import('../permissions/pages/user-overrides/user-overrides-page.component')
        .then(m => m.UserOverridesPageComponent),
  },
  {
    path: 'roles',
    canActivate: [permissionGuard],
    data: { requiredArea: 'Roles', requiredAction: 'View' },
    loadComponent: () =>
      import('../roles/pages/roles-list/roles-list-page.component')
        .then(m => m.RolesListPageComponent),
  },
  {
    path: 'roles/:roleName/permissions',
    canActivate: [permissionGuard],
    data: { requiredArea: 'Roles', requiredAction: 'Edit' },
    loadComponent: () =>
      import('../roles/pages/role-permissions/role-permissions-page.component')
        .then(m => m.RolePermissionsPageComponent),
  },
  {
    path: 'roles/:roleName/users',
    canActivate: [permissionGuard],
    data: { requiredArea: 'Roles', requiredAction: 'Assign' },
    loadComponent: () =>
      import('../roles/pages/role-users/role-users-page.component')
        .then(m => m.RoleUsersPageComponent),
  },
];
