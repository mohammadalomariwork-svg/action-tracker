import { Component, NO_ERRORS_SCHEMA, input, output } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { CommonModule } from '@angular/common';
import { ControlValueAccessor, FormsModule, NG_VALUE_ACCESSOR } from '@angular/forms';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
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
import { ProjectDecisionService } from '../../../../services/project-decision.service';
import { ProjectDecisionStats } from '../../../../models/project-decision.model';
import type { WorkspaceCalendarRules } from '../../../../services/workspace-calendar.service';
// WO-2026-12 F-3: decision stats generated from the DTOs (apishape F3Fixtures).
import F3 from '../project-decisions/testing/api-fixtures-f3.json';
// WO-2026-15 PC-1: a project response and its stats generated from the DTOs (apishape Pc1Fixtures).
import { pc1 } from '../../../../shared/testing/pc1-fixtures';
import { PROJECT_ACTUAL_END_HINT, PROJECT_ACTUAL_END_LOCKED_HINT } from '../../../../shared/utils/project-actual-dates.util';
import { todayInTimeZone } from '../../../../shared/utils/actual-dates.util';
// WO-2026-15 ST-2: project responses and objective options generated from the DTOs (apishape St2Fixtures).
import { st2 } from '../../../../shared/testing/st2-fixtures';
import { StrategicObjectiveSelectComponent } from '../../../../shared/components/strategic-objective-select/strategic-objective-select.component';
import { ProjectMeetingService } from '../../../../services/project-meeting.service';
import { isShownHere } from '../../../../core/http/server-reason';
// WO-2026-14 MM-4: AI document parsing status and meeting lists generated from the DTOs (apishape-mm4).
import { mm4 } from '../../../../shared/testing/mm4-fixtures';
import { mm5 } from '../../../../shared/testing/mm5-fixtures';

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

/** WO-2026-12 F-3: the Decisions view has its own spec; here only what the page hands it and takes back. */
@Component({ selector: 'app-project-decisions', standalone: true, template: '' })
class StubProjectDecisionsComponent {
  readonly projectId = input('');
  readonly calendar = input<WorkspaceCalendarRules | null>(null);
  readonly stats = input<ProjectDecisionStats | null>(null);
  readonly changed = output<void>();
}

/** 2026-12-08: the People panel has its own spec; here only what the page hands it and takes back. */
@Component({ selector: 'app-project-people-panel', standalone: true, template: '' })
class StubProjectPeoplePanelComponent {
  readonly projectId = input('');
  readonly workspaceId = input<string | null>(null);
  readonly changed = output<void>();
}

/** 2026-12-08: the project's earlier comments, read-only — here only what the page hands it and takes back. */
@Component({ selector: 'app-comments-section', standalone: true, template: '' })
class StubCommentsSectionComponent {
  readonly entityType = input('');
  readonly entityId = input('');
  readonly canPost = input(true);
  readonly canEditOwn = input(true);
  readonly readOnlyNote = input('');
  readonly countChange = output<number>();
}

/** 2026-12-08: the project's earlier files, read-only — here only what the page hands it and takes back. */
@Component({ selector: 'app-documents-section', standalone: true, template: '' })
class StubDocumentsSectionComponent {
  readonly entityType = input('');
  readonly entityId = input('');
  readonly canUpload = input(true);
  readonly canDelete = input(true);
  readonly countChange = output<number>();
}

/** 2026-12-08: the edit drawer's classification picker (its own spec covers it) — a value accessor only. */
@Component({
  selector: 'app-project-classification-select', standalone: true, template: '',
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: StubClassificationSelectComponent, multi: true }],
})
class StubClassificationSelectComponent implements ControlValueAccessor {
  writeValue(): void { /* the stub keeps no value */ }
  registerOnChange(): void { /* never changes */ }
  registerOnTouched(): void { /* never touched */ }
}

/** WO-2026-12 F-6: the edit drawer's owning-org-unit picker (its own spec covers it) — a value accessor the spec can drive. */
@Component({
  selector: 'app-owner-org-unit-select', standalone: true, template: '',
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: StubOwnerOrgUnitSelectComponent, multi: true }],
})
class StubOwnerOrgUnitSelectComponent implements ControlValueAccessor {
  readonly current = input<unknown>(null);
  readonly inputId = input('');
  value: string | null = null;
  private onChange: (v: string | null) => void = () => { /* set by the form */ };
  writeValue(v: string | null): void { this.value = v; }
  registerOnChange(fn: (v: string | null) => void): void { this.onChange = fn; }
  registerOnTouched(): void { /* never touched */ }
  choose(v: string | null): void { this.value = v; this.onChange(v); }
}

/** WO-2026-13 O-6: the "Created from e-mail" line has its own spec; here only what the page hands it. */
@Component({ selector: 'app-email-origin', standalone: true, template: '' })
class StubEmailOriginComponent {
  readonly entityType = input('');
  readonly entityId = input<string | null | undefined>(null);
}

const decisionStatsSvc = () => ({ stats: () => of({ success: true, data: F3.stats }) });
/** WO-2026-14 MM-4: AI document parsing off and no meetings — the page as before the Meetings view. */
const meetingsOffSvc = () => ({ featureStatus: () => of(mm4().statusOff), list: () => of(mm4().listEmptyViewer) });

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
        { provide: ProjectDecisionService, useValue: decisionStatsSvc() },
        { provide: ProjectMeetingService, useValue: meetingsOffSvc() },
        { provide: WorkspaceCalendarService, useValue: { get: () => of(null), getViaProject: () => of(null) } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(ProjectDetailComponent, {
        set: {
          imports: [CommonModule, FormsModule, HasPermissionDirective, StubRiskRegisterSectionComponent, StubProjectStatusUpdatesComponent, StubProjectDecisionsComponent, StubEmailOriginComponent],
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

  it('O-6: hands the "Created from e-mail" line its type and the project id, inside the header card', async () => {
    await render();
    const lines = fixture.debugElement.queryAll(d => d.componentInstance instanceof StubEmailOriginComponent);
    expect(lines.length).toBe(1);
    const line = lines[0].componentInstance as StubEmailOriginComponent;
    expect(line.entityType()).toBe('Project');
    expect(line.entityId()).toBe('P1');
    expect(lines[0].nativeElement.closest('.wd-merged-header')).not.toBeNull();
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
        { provide: ProjectDecisionService, useValue: decisionStatsSvc() },
        { provide: ProjectMeetingService, useValue: meetingsOffSvc() },
        { provide: WorkspaceCalendarService, useValue: {
          get: () => of(opts.timeZoneId ? { calendar: { timeZoneId: opts.timeZoneId, days: [], exceptions: [] } } : null),
          getViaProject: () => of(null),
        } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(ProjectDetailComponent, {
        set: {
          imports: [CommonModule, FormsModule, HasPermissionDirective, StubRiskRegisterSectionComponent, StubProjectStatusUpdatesComponent, StubProjectDecisionsComponent],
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

// WO-2026-12 F-3: the fifth view, Decisions, with the number of pending decisions on its button.
describe('ProjectDecisions view on the project page (WO-2026-12 F-3)', () => {
  let fixture: ComponentFixture<ProjectDetailComponent>;
  let decisionSvc: jasmine.SpyObj<ProjectDecisionService>;
  let router: jasmine.SpyObj<Router>;
  let host: HTMLElement;

  async function render(opts: { query?: Record<string, string>; stats?: ProjectDecisionStats | 'fail' } = {}): Promise<void> {
    localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY);
    decisionSvc = jasmine.createSpyObj<ProjectDecisionService>('ProjectDecisionService', ['stats', 'list']);
    decisionSvc.stats.and.returnValue(opts.stats === 'fail'
      ? throwError(() => new Error('down'))
      : of({ success: true, data: opts.stats ?? (F3.stats as ProjectDecisionStats) } as any));
    router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));
    await TestBed.configureTestingModule({
      imports: [ProjectDetailComponent],
      providers: [
        { provide: ActivatedRoute, useValue: {
          snapshot: { paramMap: convertToParamMap({ id: 'P1' }) },
          queryParamMap: new BehaviorSubject(convertToParamMap(opts.query ?? {})),
        } },
        { provide: Router, useValue: router },
        { provide: ProjectService, useValue: {
          getById: () => of({ success: true, data: project }),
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
        { provide: ProjectDecisionService, useValue: decisionSvc },
        { provide: ProjectMeetingService, useValue: meetingsOffSvc() },
        { provide: WorkspaceCalendarService, useValue: { get: () => of(null), getViaProject: () => of(null) } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(ProjectDetailComponent, {
        set: {
          imports: [CommonModule, FormsModule, HasPermissionDirective, StubRiskRegisterSectionComponent, StubProjectStatusUpdatesComponent, StubProjectDecisionsComponent],
          schemas: [NO_ERRORS_SCHEMA],
        },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectDetailComponent);
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  afterEach(() => localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY));

  const btn = () => host.querySelector('#pd-view-decisions') as HTMLButtonElement;
  const count = () => btn().querySelector('.pd-view-switch__count')?.textContent?.trim() ?? null;
  const hidden = () => btn().querySelector('.visually-hidden')?.textContent?.trim() ?? null;
  const view = () => fixture.debugElement.query(d => d.componentInstance instanceof StubProjectDecisionsComponent)
    ?.componentInstance as StubProjectDecisionsComponent | undefined;

  it('shows the pending count on the Decisions button from one stats request, whatever the view', async () => {
    await render();
    expect(count()).toBe('2');
    expect(hidden()).toBe('(2 pending)');
    expect(decisionSvc.stats).toHaveBeenCalledOnceWith('P1');
    expect(decisionSvc.list).not.toHaveBeenCalled();
    expect(view()).toBeUndefined();
    expect([...host.querySelectorAll('.pd-view-switch__btn')].map(b => b.id))
      .toEqual(['pd-view-gantt', 'pd-view-list', 'pd-view-details', 'pd-view-people', 'pd-view-risks', 'pd-view-updates', 'pd-view-decisions']);
  });

  it('says "none pending" for zero, and shows no number when the stats could not be loaded', async () => {
    await render({ stats: { ...(F3.stats as ProjectDecisionStats), pending: 0 } });
    expect(count()).toBe('0');
    expect(hidden()).toBe('(none pending)');
    TestBed.resetTestingModule();
    await render({ stats: 'fail' });
    expect(count()).toBeNull();
    expect(btn().textContent?.trim()).toBe('Decisions');
  });

  it('opens on ?view=decisions (the notifications link) with the stats; a change reloads them', async () => {
    await render({ query: { view: 'decisions' } });
    expect(btn().getAttribute('aria-pressed')).toBe('true');
    expect(host.querySelector('app-project-gantt')).toBeNull();
    expect(host.querySelector('app-milestone-section')).toBeNull();
    expect(view()?.projectId()).toBe('P1');
    expect(view()?.stats()?.pending).toBe(2);

    decisionSvc.stats.and.returnValue(of({ success: true, data: { ...(F3.stats as ProjectDecisionStats), pending: 1 } } as any));
    view()!.changed.emit();
    fixture.detectChanges();
    expect(decisionSvc.stats).toHaveBeenCalledTimes(2);
    expect(count()).toBe('1');
    expect(view()?.stats()?.pending).toBe(1);
  });

  it('remembers a choice of Decisions and writes ?view=decisions without a history entry', async () => {
    await render();
    btn().click();
    fixture.detectChanges();
    expect(localStorage.getItem(PROJECT_VIEW_STORAGE_KEY)).toBe('decisions');
    expect(router.navigate).toHaveBeenCalledWith([], jasmine.objectContaining({
      queryParams: { view: 'decisions' }, queryParamsHandling: 'merge', replaceUrl: true,
    }));
    expect(view()).toBeDefined();
  });
});

/** WO-2026-14 MM-4: the Meetings view has its own spec; here only what the page hands it and takes back. */
@Component({ selector: 'app-project-meetings', standalone: true, template: '' })
class StubProjectMeetingsComponent {
  readonly projectId = input('');
  readonly importEnabled = input<boolean | null>(null);
  readonly focusMeetingId = input<string | null>(null);
  readonly countChange = output<number>();
}

// WO-2026-14 MM-4: the Meetings view, last on the switch — offered while AI document parsing is on or
// the project has meetings; with the feature off and no meetings the page is as before. MM-5: whether the
// project has meetings is the project's own `meetingCount` (GET /api/projects/{id}) — no list request.
describe('ProjectDetailComponent — Meetings view (WO-2026-14 MM-4, MM-5)', () => {
  let fixture: ComponentFixture<ProjectDetailComponent>;
  let meetingSvc: jasmine.SpyObj<ProjectMeetingService>;
  let router: jasmine.SpyObj<Router>;
  let host: HTMLElement;
  const F = mm4();
  let statusErr: HttpErrorResponse;

  async function render(opts: {
    query?: Record<string, string>; enabled?: boolean | 'fail'; meetings?: 'none' | 'some'; stored?: string;
  } = {}): Promise<void> {
    localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY);
    if (opts.stored) localStorage.setItem(PROJECT_VIEW_STORAGE_KEY, opts.stored);
    meetingSvc = jasmine.createSpyObj<ProjectMeetingService>('ProjectMeetingService', ['featureStatus', 'list']);
    statusErr = new HttpErrorResponse({ status: 500 });
    meetingSvc.featureStatus.and.returnValue(opts.enabled === 'fail'
      ? throwError(() => statusErr)
      : of((opts.enabled ? F.statusOn : F.statusOff) as any));
    meetingSvc.list.and.returnValue(of(F.listViewer as any));
    // MM-5: the count as GET /api/projects/{id} carries it (generated: mm5().projectLead's meetingCount).
    const withCount = { ...project, meetingCount: opts.meetings === 'some' ? mm5().projectLead.data!.meetingCount : 0 };
    router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));
    await TestBed.configureTestingModule({
      imports: [ProjectDetailComponent],
      providers: [
        { provide: ActivatedRoute, useValue: {
          snapshot: { paramMap: convertToParamMap({ id: 'P1' }) },
          queryParamMap: new BehaviorSubject(convertToParamMap(opts.query ?? {})),
        } },
        { provide: Router, useValue: router },
        { provide: ProjectService, useValue: {
          getById: () => of({ success: true, data: withCount }),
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
        { provide: ProjectDecisionService, useValue: decisionStatsSvc() },
        { provide: ProjectMeetingService, useValue: meetingSvc },
        { provide: WorkspaceCalendarService, useValue: { get: () => of(null), getViaProject: () => of(null) } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(ProjectDetailComponent, {
        set: {
          imports: [CommonModule, FormsModule, HasPermissionDirective, StubRiskRegisterSectionComponent,
            StubProjectStatusUpdatesComponent, StubProjectDecisionsComponent, StubProjectMeetingsComponent],
          schemas: [NO_ERRORS_SCHEMA],
        },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectDetailComponent);
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  afterEach(() => localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY));

  const btn = () => host.querySelector('#pd-view-meetings') as HTMLButtonElement | null;
  const ids = () => [...host.querySelectorAll('.pd-view-switch__btn')].map(b => b.id);
  const view = () => fixture.debugElement.query(d => d.componentInstance instanceof StubProjectMeetingsComponent)
    ?.componentInstance as StubProjectMeetingsComponent | undefined;

  it('offers no Meetings view while the feature is off and the project has no meetings', async () => {
    await render();
    expect(btn()).toBeNull();
    expect(ids()).toEqual(['pd-view-gantt', 'pd-view-list', 'pd-view-details', 'pd-view-people', 'pd-view-risks', 'pd-view-updates', 'pd-view-decisions']);
    expect(meetingSvc.featureStatus).toHaveBeenCalledTimes(1);
    expect(meetingSvc.list).not.toHaveBeenCalled();
    expect(view()).toBeUndefined();
  });

  it('offers it last while the feature is on, without reading the list itself', async () => {
    await render({ enabled: true });
    expect(ids()[ids().length - 1]).toBe('pd-view-meetings');
    expect(btn()!.getAttribute('aria-pressed')).toBe('false');
    expect(meetingSvc.list).not.toHaveBeenCalled();
    expect(view()).toBeUndefined();
  });

  it('offers it while the feature is off when the project has meetings — from the project\'s meetingCount (MM-5)', async () => {
    await render({ meetings: 'some' });
    expect(btn()).not.toBeNull();
    expect(meetingSvc.list).not.toHaveBeenCalled();
  });

  it('offers nothing new when the status cannot be read, and does not toast it', async () => {
    await render({ enabled: 'fail' });
    expect(btn()).toBeNull();
    expect(isShownHere(statusErr)).toBeTrue();
    expect(meetingSvc.list).not.toHaveBeenCalled();
  });

  it('keeps the view for a project with meetings when the status cannot be read, without a list request (MM-5)', async () => {
    await render({ enabled: 'fail', meetings: 'some' });
    expect(meetingSvc.list).not.toHaveBeenCalled();
    expect(btn()).not.toBeNull();
  });

  it('opens on ?view=meetings&meeting= (the import notification) with the feature state and the meeting', async () => {
    await render({ enabled: true, query: { view: 'meetings', meeting: F.ids.ready } });
    expect(btn()!.getAttribute('aria-pressed')).toBe('true');
    expect(host.querySelector('app-project-gantt')).toBeNull();
    expect(view()?.projectId()).toBe('P1');
    expect(view()?.importEnabled()).toBeTrue();
    expect(view()?.focusMeetingId()).toBe(F.ids.ready);
  });

  it('keeps a link to the view even with the feature off, and passes "off" to it', async () => {
    await render({ query: { view: 'meetings' } });
    expect(btn()!.getAttribute('aria-pressed')).toBe('true');
    expect(view()?.importEnabled()).toBeFalse();
  });

  it('opens the Gantt instead of a stored Meetings choice it does not offer, and keeps the choice', async () => {
    await render({ stored: 'meetings' });
    expect(btn()).toBeNull();
    expect(view()).toBeUndefined();
    expect((host.querySelector('#pd-view-gantt') as HTMLElement).getAttribute('aria-pressed')).toBe('true');
    expect(localStorage.getItem(PROJECT_VIEW_STORAGE_KEY)).toBe('meetings');
  });

  it('remembers a choice of Meetings; choosing another view drops the notification\'s ?meeting=', async () => {
    await render({ enabled: true, query: { view: 'meetings', meeting: F.ids.ready } });
    (host.querySelector('#pd-view-decisions') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(router.navigate).toHaveBeenCalledWith([], jasmine.objectContaining({
      queryParams: { view: 'decisions', meeting: null }, queryParamsHandling: 'merge', replaceUrl: true,
    }));
    btn()!.click();
    fixture.detectChanges();
    expect(localStorage.getItem(PROJECT_VIEW_STORAGE_KEY)).toBe('meetings');
    expect(router.navigate).toHaveBeenCalledWith([], jasmine.objectContaining({ queryParams: { view: 'meetings' } }));
  });

  it('follows the count the view reports: offered while there are meetings, gone after the last is removed (feature off)', async () => {
    await render({ query: { view: 'meetings' } });
    view()!.countChange.emit(2);
    fixture.detectChanges();
    (host.querySelector('#pd-view-gantt') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(btn()).not.toBeNull();
    btn()!.click();
    fixture.detectChanges();
    view()!.countChange.emit(0);
    (host.querySelector('#pd-view-gantt') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(btn()).toBeNull();
  });
});

// 2026-12-08: Details and People are views after List; only the stats cards (with the header and
// the warnings) stay above the switch.
describe('ProjectDetailComponent — Details and People views (2026-12-08)', () => {
  let fixture: ComponentFixture<ProjectDetailComponent>;
  let router: jasmine.SpyObj<Router>;
  let getById: jasmine.Spy;
  let host: HTMLElement;

  const approval = {
    id: 'R1', projectId: 'P1', projectCode: 'PRJ-2026-001', projectName: 'Portal',
    requestedByUserId: 'u1', requestedByDisplayName: 'Layla Lead', reviewedByUserId: null, reviewedByDisplayName: null,
    status: 'Approved', reason: 'Ready to start', reviewComment: null,
    createdAt: '2026-11-03T08:00:00.000Z', reviewedAt: '2026-11-04T08:00:00.000Z',
  };
  const stats = { milestoneCount: 2, actionItemCount: 5, completionRate: 40, onTimeRate: 80, escalatedCount: 0 };

  async function render(opts: { query?: Record<string, string>; project?: unknown; approvals?: unknown[] } = {}): Promise<void> {
    localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY);
    router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));
    getById = jasmine.createSpy('getById').and.returnValue(of({ success: true, data: opts.project ?? project }));
    await TestBed.configureTestingModule({
      imports: [ProjectDetailComponent],
      providers: [
        { provide: ActivatedRoute, useValue: {
          snapshot: { paramMap: convertToParamMap({ id: 'P1' }) },
          queryParamMap: new BehaviorSubject(convertToParamMap(opts.query ?? {})),
        } },
        { provide: Router, useValue: router },
        { provide: ProjectService, useValue: { getById, getStats: () => of({ success: true, data: stats }) } },
        { provide: ActionItemService, useValue: {} },
        { provide: WorkspaceService, useValue: { getAssignableUsers: () => of({ success: true, data: [] }) } },
        { provide: ProjectWorkflowService, useValue: {
          getApprovalRequestsForProject: () => of({ success: true, data: opts.approvals ?? [] }),
          canReviewProject: () => of({ success: true, data: { canReview: false } }),
        } },
        { provide: AuthService, useValue: { currentUser$: of(null) } },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['success', 'error']) },
        { provide: ProjectPeopleService, useValue: {} },
        { provide: ProjectRiskService, useValue: { getRiskStats: () => of({ success: true, data: riskStats(1) }) } },
        { provide: ProjectDecisionService, useValue: decisionStatsSvc() },
        { provide: ProjectMeetingService, useValue: meetingsOffSvc() },
        { provide: WorkspaceCalendarService, useValue: { get: () => of(null), getViaProject: () => of(null) } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(ProjectDetailComponent, {
        set: {
          imports: [CommonModule, FormsModule, HasPermissionDirective, StubRiskRegisterSectionComponent,
            StubProjectStatusUpdatesComponent, StubProjectDecisionsComponent, StubProjectPeoplePanelComponent,
            StubCommentsSectionComponent, StubDocumentsSectionComponent],
          schemas: [NO_ERRORS_SCHEMA],
        },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectDetailComponent);
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  afterEach(() => localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY));

  const text = (n: Element | null) => (n?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const pressed = () => [...host.querySelectorAll('.pd-view-switch__btn')]
    .filter(b => b.getAttribute('aria-pressed') === 'true').map(b => b.id);
  const bar = () => host.querySelector('.pd-view-bar')!;
  const details = () => host.querySelector('.pd-details-view');
  const panel = () => fixture.debugElement.query(d => d.componentInstance instanceof StubProjectPeoplePanelComponent)
    ?.componentInstance as StubProjectPeoplePanelComponent | undefined;
  /** What the page shows before the view switch, in order (the tag, or the element's first class). */
  const aboveSwitch = () => {
    const page = host.querySelector('.wd-page')!;
    const out: string[] = [];
    for (const el of Array.from(page.children)) {
      if (el === bar()) return out;
      out.push(el.tagName.includes('-') ? el.tagName.toLowerCase() : el.classList[0]);
    }
    return out;
  };
  const follows = (a: Element, b: Element) => !!(a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING);

  it('keeps only the header, the warnings and the stats cards above the switch; Details and People come after List', async () => {
    await render({ approvals: [approval] });
    expect(aboveSwitch()).toEqual(['app-breadcrumb', 'wd-merged-header', 'app-project-date-conflicts', 'stats-grid']);
    expect([...host.querySelectorAll('.pd-view-switch__btn')].slice(0, 4).map(b => b.id))
      .toEqual(['pd-view-gantt', 'pd-view-list', 'pd-view-details', 'pd-view-people']);
    expect(text(host.querySelector('#pd-view-details'))).toBe('Details');
    expect(text(host.querySelector('#pd-view-people'))).toBe('People');
    // The default view (Gantt) carries neither the details, the approval history nor the people.
    expect(pressed()).toEqual(['pd-view-gantt']);
    expect(details()).toBeNull();
    expect(host.textContent).not.toContain("Project's Details");
    expect(host.textContent).not.toContain('Approval History');
    expect(host.querySelector('app-project-people-panel')).toBeNull();
  });

  it("opens on ?view=details with the project's fields and its approval history, after the switch", async () => {
    await render({ query: { view: 'details' }, approvals: [approval] });
    expect(pressed()).toEqual(['pd-view-details']);
    expect(follows(bar(), details()!)).toBeTrue();
    expect(text(details()!.querySelector('.wd-section-header'))).toBe("Project's Details");
    expect(text(details())).toContain('Digital Services');
    expect(text(details())).toContain('Layla Lead');
    expect(text(details())).toContain('Approval History');
    expect(text(details())).toContain('Ready to start');
    expect(host.querySelector('app-project-gantt')).toBeNull();
    expect(host.querySelector('app-milestone-section')).toBeNull();
    expect(host.querySelector('app-project-people-panel')).toBeNull();
    // Schedule changes stay below every view.
    expect(follows(details()!, host.querySelector('app-project-schedule-changes')!)).toBeTrue();
  });

  it('shows no approval history in Details while the project has no request', async () => {
    await render({ query: { view: 'details' } });
    expect(details()).not.toBeNull();
    expect(text(details())).not.toContain('Approval History');
  });

  it('shows the dependencies below the view, right before the schedule changes (WO-2026-12 F-4)', async () => {
    await render({ query: { view: 'details' } });
    const deps = host.querySelector('app-project-dependencies');
    expect(deps).not.toBeNull();
    expect(follows(details()!, deps!)).toBeTrue();
    expect(follows(deps!, host.querySelector('app-project-schedule-changes')!)).toBeTrue();
    expect((deps as unknown as { projectId: string }).projectId).toBe('P1');
    expect(host.querySelectorAll('app-project-dependencies').length).toBe(1);
  });

  it('opens on ?view=people with the People panel, and a change there reloads the project', async () => {
    await render({ query: { view: 'people' } });
    expect(pressed()).toEqual(['pd-view-people']);
    expect(panel()?.projectId()).toBe('P1');
    expect(panel()?.workspaceId()).toBe('W1');
    expect(follows(bar(), host.querySelector('app-project-people-panel')!)).toBeTrue();
    expect(details()).toBeNull();
    expect(host.querySelector('app-project-gantt')).toBeNull();

    getById.and.returnValue(of({ success: true, data: { ...project, name: 'Portal v2' } }));
    panel()!.changed.emit();
    fixture.detectChanges();
    expect(getById).toHaveBeenCalledTimes(2);
    expect(text(host.querySelector('.wd-merged-header__title'))).toBe('Portal v2');
  });

  it('hands the People panel no workspace id when the project is reached through a project role only', async () => {
    await render({ query: { view: 'people' }, project: { ...project, canOpenWorkspace: false } });
    expect(panel()?.workspaceId()).toBeNull();
  });

  // 2026-12-08: project comments and files are read-only (status updates and decisions took their place).
  it('puts no project comments or files under the views', async () => {
    for (const view of ['gantt', 'list', 'people', 'risks', 'updates', 'decisions']) {
      TestBed.resetTestingModule();
      await render({ query: { view } });
      expect(host.querySelector('app-comments-section')).withContext(view).toBeNull();
      expect(host.querySelector('app-documents-section')).withContext(view).toBeNull();
    }
  });

  it('lists the earlier project comments and files read-only in Details, only when there are any', async () => {
    await render({ query: { view: 'details' } });
    const block = host.querySelector<HTMLElement>('#pd-earlier')!;
    expect(details()!.contains(block)).toBeTrue();
    expect(block.hidden).withContext('nothing reported yet').toBeTrue();

    const commentsDe = fixture.debugElement.query(By.directive(StubCommentsSectionComponent));
    const filesDe = fixture.debugElement.query(By.directive(StubDocumentsSectionComponent));
    const comments = commentsDe.componentInstance as StubCommentsSectionComponent;
    const files = filesDe.componentInstance as StubDocumentsSectionComponent;
    const commentsWrap = (commentsDe.nativeElement as HTMLElement).parentElement!;
    const filesWrap = (filesDe.nativeElement as HTMLElement).parentElement!;
    expect([comments.entityType(), comments.entityId(), comments.canPost(), comments.canEditOwn()]).toEqual(['Project', 'P1', false, false]);
    expect([files.entityType(), files.entityId(), files.canUpload(), files.canDelete()]).toEqual(['Project', 'P1', false, false]);

    comments.countChange.emit(0);
    files.countChange.emit(0);
    fixture.detectChanges();
    expect(block.hidden).withContext('none on the project').toBeTrue();

    comments.countChange.emit(2);
    fixture.detectChanges();
    expect(block.hidden).toBeFalse();
    expect(text(block.querySelector('#pd-earlier-heading'))).toBe('Earlier project comments and files');
    expect(text(block)).toContain('add new notes and files to a status update or a decision');
    expect(commentsWrap.hidden).toBeFalse();
    expect(filesWrap.hidden).withContext('no files').toBeTrue();

    files.countChange.emit(1);
    fixture.detectChanges();
    expect(filesWrap.hidden).toBeFalse();
  });

  it('remembers a choice of Details or People and writes ?view= without a history entry', async () => {
    await render();
    (host.querySelector('#pd-view-details') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(localStorage.getItem(PROJECT_VIEW_STORAGE_KEY)).toBe('details');
    expect(router.navigate).toHaveBeenCalledWith([], jasmine.objectContaining({
      queryParams: { view: 'details' }, queryParamsHandling: 'merge', replaceUrl: true,
    }));
    expect(details()).not.toBeNull();

    (host.querySelector('#pd-view-people') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(localStorage.getItem(PROJECT_VIEW_STORAGE_KEY)).toBe('people');
    expect(pressed()).toEqual(['pd-view-people']);
    expect(details()).toBeNull();
    expect(panel()).toBeDefined();
  });
});

// 2026-12-08: the header's key facts, and the project's actual end in the edit drawer.
describe('ProjectDetailComponent — header facts and the actual end (2026-12-08)', () => {
  let fixture: ComponentFixture<ProjectDetailComponent>;
  let cmp: ProjectDetailComponent;
  let host: HTMLElement;
  let update: jasmine.Spy;

  const today = todayInTimeZone(null);
  const base = {
    ...project,
    projectType: 'strategic', projectTypeLabel: 'Strategic', status: 'active', statusLabel: 'Active',
    sponsors: [
      { userId: 's1', fullName: 'Sara Sponsor', email: 's1@example.test' },
      { userId: 's2', fullName: 'Omar Owner', email: 's2@example.test' },
    ],
    internalClassificationId: 'C1', internalClassificationName: 'Infrastructure', internalClassificationIsActive: false,
    actualStartDate: '2026-11-03T00:00:00.000Z', actualEndDate: null,
    allowedStatuses: ['active', 'onHold', 'completed', 'cancelled'],
  };
  /** The edit tests use an operational project (a strategic one needs its objective list). */
  const op = { ...base, projectType: 'operational', projectTypeLabel: 'Operational' };
  const people = {
    projectId: 'P1', leadProjectManager: null, projectManagers: [], viewers: [], teamMembers: [],
    sponsors: [{ userId: 's1', fullName: 'Sara Sponsor', email: 's1@example.test' }],
    canManage: true, canAddProjectManagers: true, myRoles: ['leadProjectManager'],
  };

  async function render(prj: unknown = base): Promise<void> {
    localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY);
    const router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));
    update = jasmine.createSpy('update').and.returnValue(of({ success: true, data: prj }));
    await TestBed.configureTestingModule({
      imports: [ProjectDetailComponent],
      providers: [
        { provide: ActivatedRoute, useValue: {
          snapshot: { paramMap: convertToParamMap({ id: 'P1' }) },
          queryParamMap: new BehaviorSubject(convertToParamMap({ view: 'details' })),
        } },
        { provide: Router, useValue: router },
        { provide: ProjectService, useValue: {
          getById: () => of({ success: true, data: prj }),
          getStats: () => of({ success: true, data: { milestoneCount: 0, actionItemCount: 0, completionRate: 0, onTimeRate: 0, escalatedCount: 0 } }),
          update,
        } },
        { provide: ActionItemService, useValue: {
          getAll: () => of({ success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 0 } }),
        } },
        { provide: WorkspaceService, useValue: {
          getAssignableUsers: () => of({ success: true, data: [] }),
          getProjectManagers: () => of({ success: true, data: [] }),
        } },
        { provide: ProjectWorkflowService, useValue: {
          getApprovalRequestsForProject: () => of({ success: true, data: [] }),
          canReviewProject: () => of({ success: true, data: { canReview: false } }),
        } },
        { provide: AuthService, useValue: { currentUser$: of(null) } },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['success', 'error']) },
        { provide: ProjectPeopleService, useValue: { get: () => of({ success: true, data: people }) } },
        { provide: ProjectRiskService, useValue: { getRiskStats: () => of({ success: true, data: riskStats(0) }) } },
        { provide: ProjectDecisionService, useValue: decisionStatsSvc() },
        { provide: ProjectMeetingService, useValue: meetingsOffSvc() },
        { provide: WorkspaceCalendarService, useValue: { get: () => of(null), getViaProject: () => of(null) } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(ProjectDetailComponent, {
        set: {
          imports: [CommonModule, FormsModule, HasPermissionDirective, StubRiskRegisterSectionComponent,
            StubProjectStatusUpdatesComponent, StubProjectDecisionsComponent, StubProjectPeoplePanelComponent,
            StubCommentsSectionComponent, StubDocumentsSectionComponent, StubClassificationSelectComponent,
            StubOwnerOrgUnitSelectComponent],
          schemas: [NO_ERRORS_SCHEMA],
        },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectDetailComponent);
    cmp = fixture.componentInstance;
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  afterEach(() => localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY));

  const text = (n: Element | null) => (n?.textContent ?? '').replace(/\s+/g, ' ').trim();
  /** A fact's value — its parts joined by a space (the parts sit apart by the flex gap, not by text). */
  const fact = (id: string) => {
    const dd = host.querySelector(`#pd-fact-${id}`)!;
    return dd.children.length ? [...dd.children].map(c => text(c)).join(' ') : text(dd);
  };
  const label = (id: string) => text(host.querySelector(`#pd-fact-${id}`)!.previousElementSibling);
  const endInput = () => host.querySelector<HTMLInputElement>('#editPrjActualEnd')!;
  const endHint = () => text(host.querySelector('#editPrjActualEndHint'));

  async function openEdit(): Promise<void> {
    cmp.openEditForm();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function chooseStatus(value: string): Promise<void> {
    const select = host.querySelector<HTMLSelectElement>('#editPrjStatus')!;
    const i = [...select.options].findIndex(o => o.textContent!.trim().toLowerCase().replace(/\s/g, '') === value.toLowerCase());
    expect(i).withContext(value).toBeGreaterThanOrEqual(0);
    select.selectedIndex = i;
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function typeEnd(value: string): Promise<void> {
    endInput().value = value;
    endInput().dispatchEvent(new Event('input'));
    fixture.detectChanges();
    await fixture.whenStable();
  }

  it('shows the managers, the classifications and the four dates in the header, above the switch', async () => {
    await render();
    const facts = host.querySelector('#pd-facts')!;
    expect(host.querySelector('.wd-merged-header')!.contains(facts)).toBeTrue();
    expect(fact('pm')).toBe('L Layla Lead');
    expect(label('sponsors')).toBe('Sponsors');
    expect(fact('sponsors')).toBe('Sara Sponsor, Omar Owner');
    expect(label('type')).toBe('Classification (global)');
    expect(fact('type')).toBe('Strategic');
    expect(host.querySelector('#pd-fact-type .badge')).not.toBeNull();
    expect(fact('classification')).toBe('Infrastructure (inactive)');
    expect(fact('planned-start')).toBe('Nov 2, 2026');
    expect(fact('planned-end')).toBe('Dec 31, 2026');
    expect(fact('actual-start')).toBe('Nov 3, 2026');
    expect(fact('actual-end')).toBe('Not finished');
    // The type badge moved out of the title's badge row into the facts.
    expect(text(host.querySelector('.wd-merged-header__title-row'))).not.toContain('Strategic');
  });

  it('says what is missing: no sponsor, no internal classification, not started, not recorded or none', async () => {
    await render({ ...base, sponsors: [], internalClassificationId: null, internalClassificationName: null,
      actualStartDate: null, status: 'completed', statusLabel: 'Completed', allowedStatuses: ['completed'] });
    expect(label('sponsors')).toBe('Sponsors');
    expect(fact('sponsors')).toBe('None');
    expect(fact('classification')).toBe('None');
    expect(fact('actual-start')).toBe('Not started');
    expect(fact('actual-end')).toBe('Not recorded');

    TestBed.resetTestingModule();
    await render({ ...base, sponsors: [base.sponsors[0]], status: 'cancelled', statusLabel: 'Cancelled', allowedStatuses: ['cancelled'] });
    expect(label('sponsors')).toBe('Sponsor');
    expect(fact('actual-end')).toBe('None');
  });

  it('shows a recorded actual end in the header and in Details', async () => {
    await render({ ...base, status: 'completed', statusLabel: 'Completed', actualEndDate: '2026-12-04T00:00:00.000Z' });
    expect(fact('actual-end')).toBe('Dec 4, 2026');
    expect(text(host.querySelector('#pd-actual-end'))).toBe('Dec 4, 2026');
  });

  it('opens the actual end only on Completed; another status puts the stored value back', async () => {
    await render(op);
    await openEdit();
    expect(endInput().disabled).toBeTrue();
    expect(endInput().getAttribute('aria-describedby')).toBe('editPrjActualEndHint');
    expect(endHint()).toBe(PROJECT_ACTUAL_END_LOCKED_HINT);

    await chooseStatus('completed');
    expect(endInput().disabled).toBeFalse();
    expect(endInput().max).toBe(today);
    expect(endHint()).toBe(PROJECT_ACTUAL_END_HINT);

    await typeEnd('2026-12-01');
    expect(cmp.editForm.actualEndDate).toBe('2026-12-01');
    await chooseStatus('onhold');
    expect(cmp.editForm.actualEndDate).toBe('');
    expect(endInput().disabled).toBeTrue();
  });

  it('completing sends no actual end when left empty (the server records today), and the typed day otherwise', async () => {
    await render(op);
    await openEdit();
    await chooseStatus('completed');
    cmp.saveEdit();
    expect(update).toHaveBeenCalledTimes(1);
    expect(update.calls.mostRecent().args[1]).toEqual(jasmine.objectContaining({ status: 'completed' }));
    expect('actualEndDate' in update.calls.mostRecent().args[1]).toBeFalse();

    await openEdit();
    await chooseStatus('completed');
    await typeEnd('2026-12-01');
    cmp.saveEdit();
    expect(update).toHaveBeenCalledTimes(2);
    expect(update.calls.mostRecent().args[1].actualEndDate).toBe('2026-12-01');
  });

  it("refuses an actual end after today or before the actual start, in the server's words, and sends nothing", async () => {
    await render({ ...op, status: 'completed', statusLabel: 'Completed', allowedStatuses: ['completed'],
      actualEndDate: '2026-12-04T00:00:00.000Z' });
    await openEdit();
    expect(endInput().disabled).toBeFalse();
    expect(cmp.editForm.actualEndDate).toBe('2026-12-04');

    await typeEnd('2999-01-01');
    cmp.saveEdit();
    expect(cmp.saveEditError).toBe(`The actual end date (2999-01-01) cannot be after today (${today}).`);
    await typeEnd('2026-11-01');
    cmp.saveEdit();
    expect(cmp.saveEditError).toBe('The actual end date (2026-11-01) cannot be before the actual start date (2026-11-03).');
    expect(update).not.toHaveBeenCalled();

    // Unchanged: nothing sent, the server keeps it; a correction is sent.
    await typeEnd('2026-12-04');
    cmp.saveEdit();
    expect('actualEndDate' in update.calls.mostRecent().args[1]).toBeFalse();
    await openEdit();
    await typeEnd('2026-12-02');
    cmp.saveEdit();
    expect(update.calls.mostRecent().args[1].actualEndDate).toBe('2026-12-02');
  });
  // WO-2026-12 F-6 step 2 (AM-1): the owning org unit in the header and in the edit drawer.
  it('shows the owning org unit after the sponsors: its name, a removed one, or None', async () => {
    await render({ ...base, ownerOrgUnitId: 'OU-7', ownerOrgUnitName: 'Digital <Services>' });
    expect(label('owner-org-unit')).toBe('Owning org unit');
    expect(fact('owner-org-unit')).toBe('Digital <Services>');
    expect(host.querySelector('#pd-fact-sponsors')!.parentElement!.nextElementSibling!.contains(host.querySelector('#pd-fact-owner-org-unit')))
      .withContext('right after Sponsors').toBeTrue();

    TestBed.resetTestingModule();
    await render({ ...base, ownerOrgUnitId: 'OU-9', ownerOrgUnitName: null });
    expect(fact('owner-org-unit')).toBe('A removed org unit');

    TestBed.resetTestingModule();
    await render(base);
    expect(fact('owner-org-unit')).toBe('None');
  });

  it('the edit drawer sends the owning org unit only when it changed: an id, or a clear', async () => {
    const owner = () => fixture.debugElement.query(d => d.componentInstance instanceof StubOwnerOrgUnitSelectComponent)
      .componentInstance as StubOwnerOrgUnitSelectComponent;
    await render({ ...op, ownerOrgUnitId: 'OU-7', ownerOrgUnitName: 'Digital Services' });
    await openEdit();
    expect(owner().value).toBe('OU-7');
    expect(owner().current()).toEqual({ id: 'OU-7', name: 'Digital Services' });
    expect(owner().inputId()).toBe('editPrjOwnerOrgUnit');

    cmp.saveEdit();
    const unchanged = update.calls.mostRecent().args[1];
    expect('ownerOrgUnitId' in unchanged || 'clearOwnerOrgUnit' in unchanged).withContext('unchanged: missing keeps').toBeFalse();

    await openEdit();
    owner().choose('ou-7');
    cmp.saveEdit();
    expect('ownerOrgUnitId' in update.calls.mostRecent().args[1]).withContext('the same id in another case').toBeFalse();

    await openEdit();
    owner().choose('OU-2');
    cmp.saveEdit();
    expect(update.calls.mostRecent().args[1].ownerOrgUnitId).toBe('OU-2');
    expect('clearOwnerOrgUnit' in update.calls.mostRecent().args[1]).toBeFalse();

    await openEdit();
    owner().choose(null);
    cmp.saveEdit();
    expect(update.calls.mostRecent().args[1].clearOwnerOrgUnit).toBeTrue();
    expect('ownerOrgUnitId' in update.calls.mostRecent().args[1]).toBeFalse();
  });
});

describe('ProjectDetailComponent — Completion and Actions done (WO-2026-15 PC-1)', () => {
  let fixture: ComponentFixture<ProjectDetailComponent>;
  let cmp: ProjectDetailComponent;
  let host: HTMLElement;

  async function render(prj: unknown, stats: unknown, view = 'details'): Promise<void> {
    localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY);
    const router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));
    await TestBed.configureTestingModule({
      imports: [ProjectDetailComponent],
      providers: [
        { provide: ActivatedRoute, useValue: {
          snapshot: { paramMap: convertToParamMap({ id: 'P1' }) },
          queryParamMap: new BehaviorSubject(convertToParamMap({ view })),
        } },
        { provide: Router, useValue: router },
        { provide: ProjectService, useValue: {
          getById: () => of({ success: true, data: prj }),
          getStats: () => of({ success: true, data: stats }),
        } },
        { provide: ActionItemService, useValue: {
          getAll: () => of({ success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 0 } }),
        } },
        { provide: WorkspaceService, useValue: {
          getAssignableUsers: () => of({ success: true, data: [] }),
          getProjectManagers: () => of({ success: true, data: [] }),
        } },
        { provide: ProjectWorkflowService, useValue: {
          getApprovalRequestsForProject: () => of({ success: true, data: [] }),
          canReviewProject: () => of({ success: true, data: { canReview: false } }),
        } },
        { provide: AuthService, useValue: { currentUser$: of(null) } },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['success', 'error']) },
        { provide: ProjectPeopleService, useValue: { get: () => of({ success: true, data: null }) } },
        { provide: ProjectRiskService, useValue: { getRiskStats: () => of({ success: true, data: riskStats(0) }) } },
        { provide: ProjectDecisionService, useValue: decisionStatsSvc() },
        { provide: ProjectMeetingService, useValue: meetingsOffSvc() },
        { provide: WorkspaceCalendarService, useValue: { get: () => of(null), getViaProject: () => of(null) } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(ProjectDetailComponent, {
        set: {
          imports: [CommonModule, FormsModule, HasPermissionDirective, StubRiskRegisterSectionComponent,
            StubProjectStatusUpdatesComponent, StubProjectDecisionsComponent, StubProjectPeoplePanelComponent,
            StubCommentsSectionComponent, StubDocumentsSectionComponent, StubClassificationSelectComponent,
            StubOwnerOrgUnitSelectComponent],
          schemas: [NO_ERRORS_SCHEMA],
        },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectDetailComponent);
    cmp = fixture.componentInstance;
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  afterEach(() => localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY));

  const text = (n: Element | null) => (n?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const card = (id: string) => ({
    value: text(host.querySelector(`#${id} .stat-card__value`)),
    label: text(host.querySelector(`#${id} .stat-card__label`)),
    hint: text(host.querySelector(`#${id} .stat-card__hint`)),
  });

  it('shows Completion from the project response and Actions done from the stats, side by side', async () => {
    const f = pc1();
    await render(f.projectActive, f.stats);

    expect(card('pd-stat-completion')).toEqual({ value: '25%', label: 'Completion', hint: 'Planned working days passed' });
    expect(card('pd-stat-actions-done')).toEqual({ value: '37.5%', label: 'Actions done', hint: 'Action items Done, else milestones' });
    // The old single card is gone: no label reads "Completion Rate".
    const labels = [...host.querySelectorAll('.stats-grid .stat-card__label')].map(l => text(l));
    expect(labels).toEqual(['Milestones', 'Action Items', 'Completion', 'Actions done', 'On-Time Delivery', 'Escalated Items']);
  });

  it('shows the server figure whatever the status — 100 when Completed, 0 for a Draft', async () => {
    const f = pc1();
    await render(f.projectCompleted, f.stats);
    expect(card('pd-stat-completion').value).toBe('100%');

    TestBed.resetTestingModule();
    await render(f.projectDraft, f.stats);
    expect(card('pd-stat-completion').value).toBe('0%');
    expect(card('pd-stat-actions-done').value).toBe('37.5%');
  });

  it('exports Completion and Actions done as two rows of the Project Info sheet', async () => {
    const f = pc1();
    await render(f.projectActive, f.stats);

    const rows = cmp.projectInfoRows(cmp.project!);
    expect(rows.find(r => r['Field'] === 'Completion')?.['Value']).toBe('25%');
    expect(rows.find(r => r['Field'] === 'Actions Done')?.['Value']).toBe('37.5%');
    expect(rows.some(r => r['Field'] === 'Completion Rate')).toBeFalse();
  });

  // PC-1 step 2 (owner, 2026-12-09): "Actions done" is the dashboards' figure (`progress`, ProjectRules.Progress), not the
  // share of items Done (`completionRate`, kept in the API and in the export under its own name).
  it("shows the dashboards' Actions done: 100 for a Completed project with an item still open, not the share of items", async () => {
    const f = pc1();
    await render(f.projectCompleted, f.statsCompleted);
    expect(f.statsCompleted.completionRate).toBe(80);
    expect(card('pd-stat-actions-done').value).toBe('100%');
  });

  it("shows the milestones' mean as Actions done when the project has no action items", async () => {
    const f = pc1();
    await render(f.projectActive, f.statsNoItems);
    expect(f.statsNoItems.completionRate).toBe(0);
    expect(card('pd-stat-actions-done').value).toBe('30%');
  });

  it('exports Actions done as the page shows it and keeps the share of items Done as its own row', async () => {
    const f = pc1();
    await render(f.projectCompleted, f.statsCompleted);

    const rows = cmp.projectInfoRows(cmp.project!);
    expect(rows.find(r => r['Field'] === 'Actions Done')?.['Value']).toBe('100%');
    expect(rows.find(r => r['Field'] === 'Share of Items Done')?.['Value']).toBe('80%');
  });

  it("hands the Gantt the same Actions done for the project bar's tooltip", async () => {
    const f = pc1();
    await render(f.projectCompleted, f.statsCompleted, 'gantt');
    const gantt = host.querySelector('app-project-gantt') as (HTMLElement & { completionRate?: number }) | null;
    expect(gantt).not.toBeNull();
    expect(gantt!.completionRate).toBe(100);
  });
});

// WO-2026-15 ST-2: the project page shows the objective with its strategy and the archived mark (header and Details),
// and its edit drawer hosts the shared objective field — the project's workspace, its current objective, locked for a
// project-role-only caller, "Required" once Save was tried — and sends an unchanged archived objective back as it is.
describe('ProjectDetailComponent — strategic objective and its strategy (WO-2026-15 ST-2)', () => {
  let fixture: ComponentFixture<ProjectDetailComponent>;
  let cmp: ProjectDetailComponent;
  let host: HTMLElement;
  let update: jasmine.Spy;
  let objectives: jasmine.Spy;

  const people = {
    projectId: 'P1', leadProjectManager: null, projectManagers: [], viewers: [], teamMembers: [],
    sponsors: [{ userId: 's1', fullName: 'Sara Sponsor', email: 's1@example.test' }],
    canManage: true, canAddProjectManagers: true, myRoles: ['leadProjectManager'],
  };

  async function render(prj: unknown): Promise<void> {
    localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY);
    const router = jasmine.createSpyObj<Router>('Router', ['navigate']);
    router.navigate.and.returnValue(Promise.resolve(true));
    update = jasmine.createSpy('update').and.returnValue(of({ success: true, data: prj }));
    objectives = jasmine.createSpy('getStrategicObjectivesForWorkspace')
      .and.returnValue(of({ success: true, data: st2().objectiveOptions }));
    await TestBed.configureTestingModule({
      imports: [ProjectDetailComponent],
      providers: [
        { provide: ActivatedRoute, useValue: {
          snapshot: { paramMap: convertToParamMap({ id: 'P1' }) },
          queryParamMap: new BehaviorSubject(convertToParamMap({ view: 'details' })),
        } },
        { provide: Router, useValue: router },
        { provide: ProjectService, useValue: {
          getById: () => of({ success: true, data: prj }),
          getStats: () => of({ success: true, data: { milestoneCount: 0, actionItemCount: 0, completionRate: 0, onTimeRate: 0, escalatedCount: 0 } }),
          getStrategicObjectivesForWorkspace: objectives,
          update,
        } },
        { provide: ActionItemService, useValue: {
          getAll: () => of({ success: true, data: { items: [], totalCount: 0, pageNumber: 1, pageSize: 100, totalPages: 0 } }),
        } },
        { provide: WorkspaceService, useValue: {
          getAssignableUsers: () => of({ success: true, data: [] }),
          getProjectManagers: () => of({ success: true, data: [] }),
        } },
        { provide: ProjectWorkflowService, useValue: {
          getApprovalRequestsForProject: () => of({ success: true, data: [] }),
          canReviewProject: () => of({ success: true, data: { canReview: false } }),
        } },
        { provide: AuthService, useValue: { currentUser$: of(null) } },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['success', 'error']) },
        { provide: ProjectPeopleService, useValue: { get: () => of({ success: true, data: people }) } },
        { provide: ProjectRiskService, useValue: { getRiskStats: () => of({ success: true, data: riskStats(0) }) } },
        { provide: ProjectDecisionService, useValue: decisionStatsSvc() },
        { provide: ProjectMeetingService, useValue: meetingsOffSvc() },
        { provide: WorkspaceCalendarService, useValue: { get: () => of(null), getViaProject: () => of(null) } },
        { provide: PermissionStateService, useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true } },
      ],
    })
      .overrideComponent(ProjectDetailComponent, {
        set: {
          imports: [CommonModule, FormsModule, HasPermissionDirective, StubRiskRegisterSectionComponent,
            StubProjectStatusUpdatesComponent, StubProjectDecisionsComponent, StubProjectPeoplePanelComponent,
            StubCommentsSectionComponent, StubDocumentsSectionComponent, StubClassificationSelectComponent,
            StubOwnerOrgUnitSelectComponent, StrategicObjectiveSelectComponent],
          schemas: [NO_ERRORS_SCHEMA],
        },
      })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectDetailComponent);
    cmp = fixture.componentInstance;
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  afterEach(() => localStorage.removeItem(PROJECT_VIEW_STORAGE_KEY));

  const text = (n: Element | null) => (n?.textContent ?? '').replace(/\s+/g, ' ').trim();
  /** The objective fact — its parts joined by a space (they sit apart by the flex gap, not by text). */
  const objectiveFact = () => [...host.querySelector('#pd-fact-objective')!.children].map(c => text(c)).join(' ');
  const field = () => fixture.debugElement.query(By.directive(StrategicObjectiveSelectComponent))
    ?.componentInstance as StrategicObjectiveSelectComponent | undefined;
  const select = () => host.querySelector<HTMLSelectElement>('#editPrjObjective')!;

  async function openEdit(): Promise<void> {
    cmp.openEditForm();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  it("shows the objective's strategy with the archived mark in the header and the Details view", async () => {
    await render(st2().projectArchivedObjective);
    expect(objectiveFact()).toBe('Grow external research income Strategy: Research Plan 2023–2025 Archived strategy');
    expect(text(host.querySelector('#pd-detail-strategy'))).toBe('Strategy: Research Plan 2023–2025 Archived strategy');
  });

  it('names an active strategy without the archived mark, and shows no objective for an operational project', async () => {
    await render(st2().projectActiveObjective);
    expect(objectiveFact()).toBe('Move every service online Strategy: Digital Strategy 2026–2028');
    expect(host.querySelector('#pd-fact-objective .badge')).toBeNull();
    expect(text(host.querySelector('#pd-detail-strategy'))).toBe('Strategy: Digital Strategy 2026–2028');

    TestBed.resetTestingModule();
    await render(st2().projectOperational);
    expect(host.querySelector('#pd-fact-objective')).toBeNull();
    expect(host.querySelector('#pd-detail-strategy')).toBeNull();
  });

  it("hosts the shared field with the project's workspace and current objective, and keeps an archived one selected", async () => {
    const p = st2().projectArchivedObjective;
    await render(p);
    await openEdit();
    const f = field()!;
    expect(f).withContext('the shared objective field').toBeTruthy();
    expect(f.workspaceId()).toBe(p.workspaceId);
    expect(f.current()).toEqual(jasmine.objectContaining({
      id: p.strategicObjectiveId!, planName: 'Research Plan 2023–2025', planArchived: true }));
    expect(f.locked()).toBeFalse();
    expect(f.showErrors()).toBeFalse();
    expect(objectives).toHaveBeenCalledOnceWith(p.workspaceId);
    expect(select().value).toBe(p.strategicObjectiveId!);
    expect(text(select().selectedOptions[0])).toBe('Grow external research income (archived strategy)');
  });

  it('sends an unchanged archived objective back as it is (the server keeps it)', async () => {
    const p = st2().projectArchivedObjective;
    await render(p);
    await openEdit();
    cmp.saveEdit();
    expect(update).toHaveBeenCalledTimes(1);
    expect(update.calls.mostRecent().args[1].strategicObjectiveId).toBe(p.strategicObjectiveId);
  });

  it('sends the objective chosen in the field; once changed, the archived one is no longer offered', async () => {
    await render(st2().projectArchivedObjective);
    await openEdit();
    const d2 = st2().objectiveOptions[1].id;
    select().value = d2;
    select().dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(cmp.editForm.strategicObjectiveId).toBe(d2);
    fixture.detectChanges();
    expect([...select().options].map(o => o.value)).not.toContain(st2().projectArchivedObjective.strategicObjectiveId!);
    cmp.saveEdit();
    expect(update.calls.mostRecent().args[1].strategicObjectiveId).toBe(d2);
  });

  it('locks the field for a caller who reaches the project only through a project role — no list is read', async () => {
    await render(st2().projectViaRole);
    await openEdit();
    expect(field()!.locked()).toBeTrue();
    expect(objectives).not.toHaveBeenCalled();
    expect(select().disabled).toBeTrue();
    expect(text(select().selectedOptions[0])).toBe('Grow external research income (archived strategy)');
  });

  it('says "Required" once Save was tried without an objective, and sends nothing', async () => {
    await render(st2().projectActiveObjective);
    await openEdit();
    select().value = '';
    select().dispatchEvent(new Event('change'));
    fixture.detectChanges();
    await fixture.whenStable();
    cmp.saveEdit();
    fixture.detectChanges();
    expect(update).not.toHaveBeenCalled();
    expect(field()!.showErrors()).toBeTrue();
    expect(text(host.querySelector('#editPrjObjective-error'))).toBe('Required for strategic projects.');
  });

  it("shows the server's refusal of an archived strategy's objective in the drawer", async () => {
    await render(st2().projectActiveObjective);
    await openEdit();
    const body = st2().refusals.objectiveArchived;
    update.and.returnValue(throwError(() => new HttpErrorResponse({ status: 400, error: body })));
    cmp.saveEdit();
    expect(cmp.saveEditError).toBe('This objective belongs to an archived strategy.');
  });
});
