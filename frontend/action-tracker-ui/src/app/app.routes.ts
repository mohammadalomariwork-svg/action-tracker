import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';
import { loginGuard } from './core/guards/login.guard';
import { roleGuard } from './core/guards/role.guard';
import { adminGuard } from './core/guards/admin.guard';
import { permissionGuard } from './core/guards/permission-data.guard';
import { dashboardMatcher, strategyAddressGuard } from './features/dashboard/dashboard-view/dashboard.matcher';
import { dashboardLeaveGuard } from './features/dashboard/dashboard-view/dashboard-leave.guard';

export const routes: Routes = [
  { path: '', redirectTo: 'dashboard', pathMatch: 'full' },

  {
    path: 'login',
    canActivate: [loginGuard],
    loadComponent: () =>
      import('./features/auth/login/login.component').then(m => m.LoginComponent),
  },

  {
    path: 'unauthorized',
    loadComponent: () =>
      import('./features/auth/unauthorized/unauthorized.component').then(
        m => m.UnauthorizedComponent
      ),
  },

  {
    path: 'access-denied',
    loadComponent: () =>
      import('./core/pages/access-denied/access-denied.component').then(
        m => m.AccessDeniedComponent
      ),
  },

  // MSAL redirect landing page. By the time this route activates,
  // handleRedirectPromise() in app.config.ts has already exchanged the auth
  // code for a local JWT and persisted the session. Send the user to the
  // dashboard — authGuard will bounce them to /login if init failed.
  { path: 'auth_fallback', redirectTo: 'dashboard', pathMatch: 'full' },

  // WO-2026-13 O-3: the Outlook add-in's task pane — no shell; Office.js is loaded by these routes only.
  {
    path: 'outlook-addin',
    loadChildren: () =>
      import('./features/outlook-addin/outlook-addin.routes').then(m => m.OUTLOOK_ADDIN_ROUTES),
  },

  {
    path: '',
    loadComponent: () =>
      import('./layout/layout.component').then(m => m.LayoutComponent),
    canActivate: [authGuard],
    children: [
      // Every dashboard: /dashboard (the user's first), /dashboard/:id, and the addresses of the old pages
      {
        matcher: dashboardMatcher,
        canActivate: [permissionGuard, strategyAddressGuard],
        canDeactivate: [dashboardLeaveGuard],   // WO-2026-12 W-7: the roadmap scenario's moves are not saved
        data: { requiredArea: 'Dashboard', requiredAction: 'View' },
        loadComponent: () =>
          import('./features/dashboard/dashboard-view/dashboard-view.component').then(
            m => m.DashboardViewComponent
          ),
      },
      {
        path: 'management',
        canActivate: [permissionGuard],
        data: { requiredArea: 'ManagementDashboard', requiredAction: 'View' },
        loadComponent: () =>
          import('./features/management/management-dashboard/management-dashboard.component').then(
            m => m.ManagementDashboardComponent
          ),
      },
      {
        path: 'actions',
        loadComponent: () =>
          import('./features/actions/action-list/action-list.component').then(
            m => m.ActionListComponent
          ),
      },
      {
        path: 'actions/new',
        loadComponent: () =>
          import('./features/actions/action-form/action-form.component').then(
            m => m.ActionFormComponent
          ),
      },
      {
        path: 'actions/:id/edit',
        canActivate: [permissionGuard],
        data: { requiredArea: 'ActionItems', requiredAction: 'Edit' },
        loadComponent: () =>
          import('./features/actions/action-form/action-form.component').then(
            m => m.ActionFormComponent
          ),
      },
      {
        path: 'actions/:id/view',
        loadComponent: () =>
          import('./features/actions/action-detail/action-detail.component').then(
            m => m.ActionDetailComponent
          ),
      },
      {
        path: 'reports',
        canActivate: [permissionGuard],
        data: { requiredArea: 'Reports', requiredAction: 'View' },
        loadComponent: () =>
          import('./features/reports/reports.component').then(
            m => m.ReportsComponent
          ),
      },
      {
        path: 'workspaces',
        canActivate: [permissionGuard],
        data: { requiredArea: 'Workspaces', requiredAction: 'View' },
        loadChildren: () =>
          import('./features/workspaces/workspace.routes').then(m => m.default),
      },
      {
        path: 'strategy',
        canActivate: [permissionGuard],
        data: { requiredArea: 'StrategicPlans', requiredAction: 'View' },
        loadChildren: () =>
          import('./features/strategy/strategy.routes').then(m => m.STRATEGY_ROUTES),
      },
      {
        path: 'projects',
        loadChildren: () =>
          import('./features/projects/project.routes').then(m => m.default),
      },
      {
        path: 'action-items',
        loadChildren: () =>
          import('./features/action-items/action-item.routes').then(m => m.default),
      },
      {
        path: 'approvals',
        loadComponent: () =>
          import('./features/workflow/my-approvals/my-approvals.component').then(
            m => m.MyApprovalsComponent
          ),
        data: { title: 'My Approvals' },
      },
      {
        path: 'notifications',
        loadComponent: () =>
          import('./features/notifications/notifications-page/notifications-page.component').then(
            m => m.NotificationsPageComponent
          ),
      },
      {
        path: 'profile',
        loadComponent: () =>
          import('./features/profile/profile.component').then(
            m => m.ProfileComponent
          ),
      },
      {
        path: 'admin',
        loadChildren: () =>
          import('./features/admin/admin.routes').then(m => m.ADMIN_ROUTES),
        canActivate: [authGuard],
      },
      {
        path: 'admin/users',
        canActivate: [permissionGuard],
        data: { requiredArea: 'UserManagement', requiredAction: 'View' },
        loadChildren: () =>
          import('./features/user-management/user-management.routes').then(
            m => m.USER_MANAGEMENT_ROUTES
          ),
      },
    ],
  },

  { path: '**', redirectTo: 'dashboard' },
];
