import { Routes } from '@angular/router';
import { authGuard } from '../../core/guards/auth.guard';
import { permissionGuard } from '../../core/guards/permission-data.guard';
import { unsavedChangesGuard } from '../admin/dashboards/unsaved-changes.guard';
import { meetingLinkChanged, meetingLinkGuard } from './meeting-link.guard';

const projectRoutes: Routes = [
  {
    path: 'my',
    loadComponent: () =>
      import('./components/my-projects/my-projects.component').then(m => m.MyProjectsComponent),
    canActivate: [authGuard],
  },
  {
    path: 'new',
    loadComponent: () =>
      import('./components/project-form/project-form.component').then(m => m.ProjectFormComponent),
    canActivate: [authGuard, permissionGuard],
    data: { requiredArea: 'Projects', requiredAction: 'Create' },
  },
  {
    path: 'edit/:id',
    loadComponent: () =>
      import('./components/project-form/project-form.component').then(m => m.ProjectFormComponent),
    canActivate: [authGuard, permissionGuard],
    data: { requiredArea: 'Projects', requiredAction: 'Edit' },
  },
  {
    path: ':projectId/milestones/:milestoneId',
    loadComponent: () =>
      import('./components/milestone-detail/milestone-detail.component').then(m => m.MilestoneDetailComponent),
    canActivate: [authGuard],
  },
  {
    path: ':projectId/risks/:riskId',
    loadComponent: () =>
      import('./components/risk-detail/risk-detail.component').then(m => m.RiskDetailComponent),
    canActivate: [authGuard],
  },
  {
    // WO-2026-14 MM-5: a meeting's review and convert — its own address, like a milestone or a risk.
    path: ':projectId/meetings/:meetingId',
    loadComponent: () =>
      import('./components/meeting-review/meeting-review.component').then(m => m.MeetingReviewComponent),
    canActivate: [authGuard],
    canDeactivate: [unsavedChangesGuard],
  },
  {
    path: ':id',
    loadComponent: () =>
      import('./components/project-detail/project-detail.component').then(m => m.ProjectDetailComponent),
    // MM-5: `?meeting=` of a meeting whose minutes have been read opens its review.
    canActivate: [authGuard, meetingLinkGuard],
    runGuardsAndResolvers: meetingLinkChanged,
  },
];

export default projectRoutes;
