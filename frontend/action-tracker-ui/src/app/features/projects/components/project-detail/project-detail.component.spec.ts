import { Component, NO_ERRORS_SCHEMA, input, output } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { BehaviorSubject, of, throwError } from 'rxjs';

import { ProjectDetailComponent } from './project-detail.component';
import { ProjectService } from '../../services/project.service';
import { ActionItemService } from '../../../../core/services/action-item.service';
import { WorkspaceService } from '../../../workspaces/services/workspace.service';
import { ProjectWorkflowService } from '../../../../services/project-workflow.service';
import { AuthService } from '../../../../core/services/auth.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ProjectPeopleService } from '../../../../services/project-people.service';
import { ProjectRiskService } from '../../../../services/project-risk.service';
import { WorkspaceCalendarService } from '../../../../services/workspace-calendar.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import { ProjectRiskStats } from '../../../../models/project-risk.model';
import { PROJECT_VIEW_STORAGE_KEY } from '../../../../shared/utils/project-view.util';
import { ProjectStatusUpdateState } from '../../../../models/project-status-update.model';
// WO-2026-12 F-2: project responses generated from the DTOs (apishape F2Fixtures).
import F2 from '../project-status-updates/testing/api-fixtures-f2.json';

/** The register itself is covered by its own spec; here only what the page hands it. */
@Component({ selector: 'app-risk-register-section', standalone: true, template: '' })
class StubRiskRegisterSectionComponent {
  readonly projectId = input('');
  readonly workspaceId = input('');
  readonly canManage = input(true);
  readonly viaProjectRole = input(false);
  readonly stats = input<ProjectRiskStats | null>(null);
  readonly changed = output<void>();
}

/** WO-2026-12 F-2: the Status updates view has its own spec; here only what the page hands it and takes back. */
@Component({ selector: 'app-project-status-updates', standalone: true, template: '' })
class StubProjectStatusUpdatesComponent {
  readonly projectId = input('');
  readonly timeZoneId = input<string | null>(null);
  readonly stateChange = output<ProjectStatusUpdateState>();
}

const riskStats = (openRisks: number): ProjectRiskStats => ({
  totalRisks: openRisks + 2, openRisks, criticalCount: 0, highCount: 1, mediumCount: 1, lowCount: 0,
  closedCount: 2, overdueCount: 0, riskCount: openRisks + 1, issueCount: 1,
});

const project = {
  id: 'P1', projectCode: 'PRJ-2026-001', name: 'Portal', workspaceId: 'W1', workspaceTitle: 'Digital Services',
  projectType: 1, projectTypeLabel: 'Operational', status: 2, statusLabel: 'Active', priority: 2, priorityLabel: 'Medium',
  projectManagerUserId: 'u1', projectManagerName: 'Layla Lead', sponsors: [],
  plannedStartDate: '2026-11-02T00:00:00.000Z', plannedEndDate: '2026-12-31T00:00:00.000Z',
  canManage: true, canManageItems: true, canOpenWorkspace: true, canSubmit: false, allowedStatuses: [],
  myRoles: ['leadProjectManager'], createdAt: '2026-11-01T08:00:00.000Z',
};

// WO-2026-11 P-5: the project page's third view, Risks, with the number of open risks on its button.
describe('ProjectDetailComponent — Risks view (WO-2026-11 P-5)', () => {
  let fixture: ComponentFixture<ProjectDetailComponent>;
  let riskSvc: jasmine.SpyObj<ProjectRiskService>;
  let router: jasmine.SpyObj<Router>;
  let query$: BehaviorSubject<ReturnType<typeof convertToParamMap>>;
  let host: HTMLElement;

  async function render(opts: {
    query?: Record<string, string>; stored?: string | null; stats?: ProjectRiskStats | 'fail'; project?: unknown;
  } = {}): Promise<void> {
    localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY);
    if (opts.stored) localStorage.setItem(PROJECT_VIEW_STORAGE_KEY, opts.stored);
    riskSvc = jasmine.createSpyObj<ProjectRiskService>('ProjectRiskService', ['getRiskStats', 'getRisksByProject']);
    riskSvc.getRiskStats.and.returnValue(opts.stats === 'fail'
      ? throwError(() => new Error('down'))
      : of({ success: true, data: opts.stats ?? riskStats(3) } as any));
    router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));
    query$ = new BehaviorSubject(convertToParamMap(opts.query ?? {}));

    await TestBed.configureTestingModule({
      imports: [ProjectDetailComponent],
      providers: [
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 'P1' }) }, queryParamMap: query$ } },
        { provide: Router, useValue: router },
        { provide: ProjectService, useValue: {
          getById: () => of({ success: true, data: opts.project ?? project }),
          getStats: () => of({ success: true, data: null }),
        } },
        { provide: ActionItemService, useValue: {} },
        { provide: WorkspaceService, useValue: { getAssignableUsers: () => of({ success: true, data: [] }) } },
        { provide: ProjectWorkflowService, useValue: {
          getApprovalRequestsForProject: () => of({ success: true, data: [] }),
          canReviewProject: () => of({ success: true, data: { canReview: false } }),
        } },
        { provide: AuthService, useValue: { currentUser$: of(null) } },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['success', 'error']) },
        { provide: ProjectPeopleService, useValue: {} },
        { provide: ProjectRiskService, useValue: riskSvc },
        { provide: WorkspaceCalendarService, useValue: { get: () => of(null), getViaProject: () => of(null) } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(ProjectDetailComponent, {
        set: {
          imports: [CommonModule, FormsModule, HasPermissionDirective, StubRiskRegisterSectionComponent, StubProjectStatusUpdatesComponent],
          schemas: [NO_ERRORS_SCHEMA],
        },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectDetailComponent);
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  afterEach(() => localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY));

  const risksBtn = () => host.querySelector('#pd-view-risks') as HTMLButtonElement;
  const pressed = () => [...host.querySelectorAll('.pd-view-switch__btn')]
    .filter(b => b.getAttribute('aria-pressed') === 'true').map(b => b.id);
  const sections = () => host.querySelectorAll('app-risk-register-section');
  const section = () => fixture.debugElement.query(d => d.componentInstance instanceof StubRiskRegisterSectionComponent)
    ?.componentInstance as StubRiskRegisterSectionComponent | undefined;
  const count = () => risksBtn().querySelector('.pd-view-switch__count')?.textContent?.trim() ?? null;
  const hidden = () => risksBtn().querySelector('.visually-hidden')?.textContent?.trim() ?? null;

  it('opens on ?view=risks with the register once and nothing of the Gantt or the List', async () => {
    await render({ query: { view: 'risks' } });
    expect(pressed()).toEqual(['pd-view-risks']);
    expect(sections().length).toBe(1);
    expect(host.querySelector('app-project-gantt')).toBeNull();
    expect(host.querySelector('app-milestone-section')).toBeNull();
    expect(section()?.stats()?.openRisks).toBe(3);
    expect(section()?.canManage()).toBeTrue();
    expect(section()?.viaProjectRole()).toBeFalse();
  });

  it('shows the open count on the Risks button from one stats request, whatever the view', async () => {
    await render();
    expect(pressed()).toEqual(['pd-view-gantt']);
    expect(host.querySelector('app-project-gantt')).not.toBeNull();
    expect(sections().length).toBe(0);
    expect(count()).toBe('3');
    expect(hidden()).toBe('(3 open)');
    expect(riskSvc.getRiskStats).toHaveBeenCalledOnceWith('P1');
    expect(riskSvc.getRisksByProject).not.toHaveBeenCalled();
    expect(host.querySelector('.pd-view-switch')?.getAttribute('aria-label')).toBe('Project view');
  });

  it('says "none open" for zero, and shows no number when the stats could not be loaded', async () => {
    await render({ stats: riskStats(0) });
    expect(count()).toBe('0');
    expect(hidden()).toBe('(none open)');
    TestBed.resetTestingModule();
    await render({ stats: 'fail' });
    expect(count()).toBeNull();
    expect(risksBtn().textContent?.trim()).toBe('Risks');
  });

  it('remembers a choice of Risks and writes ?view=risks without a history entry', async () => {
    await render();
    risksBtn().click();
    fixture.detectChanges();
    expect(localStorage.getItem(PROJECT_VIEW_STORAGE_KEY)).toBe('risks');
    expect(router.navigate).toHaveBeenCalledWith([], jasmine.objectContaining({
      queryParams: { view: 'risks' }, queryParamsHandling: 'merge', replaceUrl: true,
    }));
    expect(pressed()).toEqual(['pd-view-risks']);
    expect(sections().length).toBe(1);
  });

  it('opens on the remembered Risks view, and a deep link is not remembered', async () => {
    await render({ stored: 'risks' });
    expect(pressed()).toEqual(['pd-view-risks']);
    TestBed.resetTestingModule();
    await render({ stored: 'gantt', query: { view: 'risks' } });
    expect(pressed()).toEqual(['pd-view-risks']);
    expect(localStorage.getItem(PROJECT_VIEW_STORAGE_KEY)).toBe('gantt');
    query$.next(convertToParamMap({ view: 'list' }));
    fixture.detectChanges();
    expect(pressed()).toEqual(['pd-view-list']);
    expect(sections().length).toBe(0);
  });

  it('reloads the stats when the register reports a change, and the button follows', async () => {
    await render({ query: { view: 'risks' } });
    riskSvc.getRiskStats.and.returnValue(of({ success: true, data: riskStats(2) } as any));
    section()!.changed.emit();
    fixture.detectChanges();
    expect(riskSvc.getRiskStats).toHaveBeenCalledTimes(2);
    expect(count()).toBe('2');
    expect(section()?.stats()?.openRisks).toBe(2);
  });
});

// WO-2026-12 F-2: the fourth view, Status updates, and the stale badge by the title.
describe('ProjectDetailComponent — Status updates and the stale badge (WO-2026-12 F-2)', () => {
  let fixture: ComponentFixture<ProjectDetailComponent>;
  let router: jasmine.SpyObj<Router>;
  let host: HTMLElement;

  async function render(opts: { project: unknown; query?: Record<string, string>; timeZoneId?: string }): Promise<void> {
    localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY);
    router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));
    await TestBed.configureTestingModule({
      imports: [ProjectDetailComponent],
      providers: [
        { provide: ActivatedRoute, useValue: {
          snapshot: { paramMap: convertToParamMap({ id: (opts.project as { id: string }).id }) },
          queryParamMap: new BehaviorSubject(convertToParamMap(opts.query ?? {})),
        } },
        { provide: Router, useValue: router },
        { provide: ProjectService, useValue: {
          getById: () => of({ success: true, data: opts.project }),
          getStats: () => of({ success: true, data: null }),
        } },
        { provide: ActionItemService, useValue: {} },
        { provide: WorkspaceService, useValue: { getAssignableUsers: () => of({ success: true, data: [] }) } },
        { provide: ProjectWorkflowService, useValue: {
          getApprovalRequestsForProject: () => of({ success: true, data: [] }),
          canReviewProject: () => of({ success: true, data: { canReview: false } }),
        } },
        { provide: AuthService, useValue: { currentUser$: of(null) } },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['success', 'error']) },
        { provide: ProjectPeopleService, useValue: {} },
        { provide: ProjectRiskService, useValue: { getRiskStats: () => of({ success: true, data: riskStats(1) }) } },
        { provide: WorkspaceCalendarService, useValue: {
          get: () => of(opts.timeZoneId ? { calendar: { timeZoneId: opts.timeZoneId, days: [], exceptions: [] } } : null),
          getViaProject: () => of(null),
        } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(ProjectDetailComponent, {
        set: {
          imports: [CommonModule, FormsModule, HasPermissionDirective, StubRiskRegisterSectionComponent, StubProjectStatusUpdatesComponent],
          schemas: [NO_ERRORS_SCHEMA],
        },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectDetailComponent);
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  afterEach(() => localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY));

  const badge = () => host.querySelector('#pd-stale-badge') as HTMLButtonElement | null;
  const text = (n: Element | null) => (n?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const updates = () => fixture.debugElement.query(d => d.componentInstance instanceof StubProjectStatusUpdatesComponent)
    ?.componentInstance as StubProjectStatusUpdatesComponent | undefined;

  it('shows the stale badge with the days since the last update, and opens Status updates from it', async () => {
    await render({ project: F2.staleProject });
    expect(text(badge())).toBe('Stale · last update 18 days ago — open Status updates');
    expect(host.querySelector('#pd-view-updates .visually-hidden')?.textContent).toBe('(stale)');
    expect(updates()).toBeUndefined();
    badge()!.click();
    fixture.detectChanges();
    expect(router.navigate).toHaveBeenCalledWith([], jasmine.objectContaining({ queryParams: { view: 'updates' } }));
    expect(host.querySelector('#pd-view-updates')?.getAttribute('aria-pressed')).toBe('true');
    expect(updates()?.projectId()).toBe(F2.staleProject.id);
  });

  it("hands the view the workspace calendar's time zone (the report date's today)", async () => {
    await render({ project: F2.staleProject, query: { view: 'updates' }, timeZoneId: 'Asia/Dubai' });
    expect(updates()?.timeZoneId()).toBe('Asia/Dubai');
  });

  it('says "no status update yet" for a stale project that never had one', async () => {
    await render({ project: F2.neverUpdatedProject });
    expect(text(badge())).toBe('Stale · no status update yet — open Status updates');
  });

  it('shows no badge for a project that is not stale', async () => {
    await render({ project: { ...F2.staleProject, isStale: false, daysSinceStatusUpdate: 2 } });
    expect(badge()).toBeNull();
    expect(host.querySelector('#pd-view-updates .pd-view-switch__stale')).toBeNull();
  });

  it('opens on ?view=updates and drops the badge when the view reports a fresh update', async () => {
    await render({ project: F2.staleProject, query: { view: 'updates' } });
    expect(host.querySelector('app-project-gantt')).toBeNull();
    expect(host.querySelector('app-milestone-section')).toBeNull();
    expect(badge()).not.toBeNull();
    updates()!.stateChange.emit({
      projectId: F2.staleProject.id, lastStatusUpdateAt: '2026-12-07T10:00:00.000Z', daysSinceStatusUpdate: 0,
      isStale: false, staleAfterDays: 14, canWrite: true, canRequestStatusUpdate: true,
    });
    fixture.detectChanges();
    expect(badge()).toBeNull();
  });
});
