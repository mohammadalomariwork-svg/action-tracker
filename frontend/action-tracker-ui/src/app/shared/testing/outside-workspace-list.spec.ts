import { ChangeDetectorRef, Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, RouterStateSnapshot, UrlTree } from '@angular/router';

import { ActionItem } from '../../core/models/action-item.model';
import { ActionDetailComponent } from '../../features/actions/action-detail/action-detail.component';
import { SubItemsSectionComponent } from '../../features/actions/action-detail/sub-items-section/sub-items-section.component';
import { ActionFormComponent } from '../../features/actions/action-form/action-form.component';
import { ActionListComponent } from '../../features/actions/action-list/action-list.component';
import { MilestoneDetailComponent } from '../../features/projects/components/milestone-detail/milestone-detail.component';
import { MyProjectsComponent } from '../../features/projects/components/my-projects/my-projects.component';
import { ProjectDetailComponent } from '../../features/projects/components/project-detail/project-detail.component';
import { ProjectFormComponent } from '../../features/projects/components/project-form/project-form.component';
import { ProjectResponse } from '../../features/projects/models/project.models';
import { RiskFormComponent } from '../../features/projects/risk-form/risk-form.component';
import { WorkspaceListComponent } from '../../features/workspaces/components/workspace-list/workspace-list.component';
import { topLevelWorkspaceGuard } from '../../features/workspaces/top-level-workspace.guard';
import { AuthService } from '../../core/services/auth.service';
import { canReadWorkspaceFormLists, isInWorkspaceList } from '../utils/workspace-list-access.util';
import { API_ACTION_ITEMS, API_MILESTONES } from './api-fixtures';
import { apiPage, provideApi, texts } from './api-responder';
import { f6 } from './f6-fixtures';
import { st2 } from './st2-fixtures';
import { of } from 'rxjs';

/**
 * WO-2026-16 SW-2b: a workspace's routes answer only people who have it in their workspace list — 404 for everyone
 * else. For such a person (`inWorkspaceList: false`) no screen of a project or an action item may ask a workspace
 * route, and the workspace is text, not a link. (Every persona against the real API: the package's harness.)
 */
const ME = 'u-me';
/** Requests to one workspace's own routes, and the workspace form lists kept under /projects. */
const workspaceReads = (api: { requests: { url: string; method: string }[] }) => api.requests.map(r => r.url)
  .filter(u => /\/workspaces\/[^/?]+\/|\/workspaces\/[0-9a-f]{8}-|strategic-objectives-for-workspace/.test(u));
const asked = (api: { requests: { url: string }[] }, end: string) => api.requests.filter(r => r.url.endsWith(end)).length;
const workspaceLinks = (host: HTMLElement) => [...host.querySelectorAll('a[href*="/workspaces/"]')];

function start<T>(component: Type<T>, routes: Record<string, unknown>, params: Record<string, string> = {}, before?: (c: T) => void) {
  const api = provideApi(routes, params);
  TestBed.configureTestingModule({ providers: [...api.providers, { provide: AuthService, useValue: { currentUser$: of({ userId: ME }) } }] });
  spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
  const fixture = TestBed.createComponent(component);
  before?.(fixture.componentInstance);
  const refresh = () => { fixture.debugElement.injector.get(ChangeDetectorRef).markForCheck(); fixture.detectChanges(); };
  refresh();
  refresh();
  return { api, fixture, refresh, c: fixture.componentInstance, host: fixture.nativeElement as HTMLElement };
}

describe('Outside the workspace list: action items (SW-2b)', () => {
  const base = { ...API_ACTION_ITEMS[0], canWork: true, canEdit: true, viaProjectRole: false } as unknown as ActionItem;
  const standalone = { ...base, projectId: undefined, projectName: undefined, milestoneId: undefined, isStandalone: true, inWorkspaceList: false } as unknown as ActionItem;
  const ofProject = { ...base, projectId: 'P1', projectName: 'Portal', milestoneId: undefined, isStandalone: false, inWorkspaceList: false } as unknown as ActionItem;
  const routes = (item: ActionItem) => ({ [`/action-items/${item.id}`]: item, [`/action-items/${item.id}/calendar`]: null });

  for (const [name, item, back] of [['standalone', standalone, 'Back to My Actions'], ['of a project', ofProject, 'Back to Project']] as const) {
    it(`the action page, ${name}: calendar and assignees through the item, the workspace as text`, () => {
      const { api, host, c } = start(ActionDetailComponent, routes(item), { id: item.id });
      expect(workspaceReads(api)).toEqual([]);
      expect(asked(api, `/action-items/${item.id}/calendar`)).toBe(1);
      expect(asked(api, `/action-items/${item.id}/assignable-users`)).toBe(1);
      expect(asked(api, '/projects/P1/calendar') + asked(api, '/projects/P1/assignable-users')).toBe(0);
      expect(workspaceLinks(host)).toEqual([]);
      expect(host.textContent).toContain(item.workspaceTitle);
      expect(c.backLabel()).toBe(back);
      expect(c.backRoute()).toEqual(name === 'standalone' ? ['/actions'] : ['/projects', 'P1']);
      expect(c.breadcrumbItems()[1]).toEqual({ label: item.workspaceTitle });
    });

    it(`the edit page, ${name}: the same, and the item's own workspace stays chosen`, () => {
      const { api, c, host } = start(ActionFormComponent, { ...routes(item), '/workspaces': [{ id: 'other', title: 'Mine', isActive: true }] }, { id: item.id });
      expect(workspaceReads(api)).toEqual([]);
      expect(asked(api, `/action-items/${item.id}/calendar`)).toBe(1);
      expect(asked(api, `/action-items/${item.id}/assignable-users`)).toBe(1);
      expect(c.form.getRawValue().workspaceId).toBe(item.workspaceId);
      if (name !== 'standalone') return;
      const select = host.querySelector<HTMLSelectElement>('select#workspaceId')!;
      expect(select.selectedOptions[0].textContent!.trim()).toBe(item.workspaceTitle);
      // Moved to a workspace of the caller's own: that workspace's routes answer.
      c.form.get('workspaceId')!.setValue('other');
      TestBed.tick();
      expect(workspaceReads(api).map(u => u.replace(/.*\/workspaces/, ''))).toEqual(jasmine.arrayWithExactContents(['/other/assignable-users', '/other/calendar']));
    });

    it(`the My Actions drawer, ${name}`, () => {
      const { api, c, refresh, host } = start(ActionListComponent, { ...routes(item), '/action-items/my-actions': apiPage([item]) });
      c.openEditActionForm(item);
      refresh();
      expect(workspaceReads(api)).toEqual([]);
      expect(asked(api, `/action-items/${item.id}/calendar`)).toBe(1);
      expect(asked(api, `/action-items/${item.id}/assignable-users`)).toBe(1);
      expect(workspaceLinks(host)).toEqual([]);
    });
  }

  it('sub-items: calendar and people through the item', () => {
    const api = provideApi({ '/sub-items': { items: [], parentAcceptsChanges: true }, '/calendar': null });
    TestBed.configureTestingModule({ providers: api.providers });
    const fixture = TestBed.createComponent(SubItemsSectionComponent);
    fixture.componentRef.setInput('actionItem', standalone);
    fixture.detectChanges();
    (fixture.componentInstance as unknown as { loadAssignableUsers(): void }).loadAssignableUsers();
    expect(workspaceReads(api)).toEqual([]);
    expect(asked(api, `/action-items/${standalone.id}/calendar`)).toBe(1);
    expect(asked(api, `/action-items/${standalone.id}/assignable-users`)).toBe(1);
  });

  it('somebody with the workspace in their list reads the workspace and has the link, as before', () => {
    const item = { ...standalone, inWorkspaceList: undefined } as unknown as ActionItem;
    const { api, host, c } = start(ActionDetailComponent, routes(item), { id: item.id });
    expect(workspaceReads(api).map(u => u.replace(/.*\/workspaces\/[^/]+/, ''))).toEqual(jasmine.arrayWithExactContents(['/assignable-users', '/calendar']));
    expect(asked(api, `/action-items/${item.id}/calendar`) + asked(api, `/action-items/${item.id}/assignable-users`)).toBe(0);
    expect(workspaceLinks(host).length).toBeGreaterThan(0);
    expect(c.backLabel()).toBe('Back to Workspace');
  });
});

describe('Outside the workspace list: projects (SW-2b)', () => {
  const project = { ...st2().projectActiveObjective, inWorkspaceList: false } as ProjectResponse;
  const pm = (userId: string) => ({ userId, userName: userId, email: `${userId}@example.org`, orgUnitName: '', addedAt: '2030-01-01T00:00:00Z' });
  /** The page's other blocks, as the API answers a project without conflicts, changes or dependencies. */
  const blocks = (id: string) => ({
    [`/projects/${id}/date-conflicts`]: { projectId: id, plannedDatesFrozen: false, milestonesOutsideProject: [], itemsOutsideMilestone: [], itemsWithoutMilestone: [], conflictCount: 0 },
    [`/projects/${id}/schedule-changes`]: { projectId: id, hasBaseline: false, changes: [] },
    [`/projects/${id}/dependencies`]: { needs: [], neededBy: [], inside: [], canAdd: false },
  });
  const routes = (pms: string[], p: ProjectResponse = project) => ({
    ...blocks(p.id),
    [`/projects/${p.id}`]: p, [`/projects/${p.id}/people`]: f6().projectPeople, [`/projects/${p.id}/calendar`]: null,
    [`/projects/${p.id}/project-managers`]: pms.map(pm), [`/strategic-objectives-for-workspace/${p.workspaceId}`]: st2().objectiveOptions,
  });
  const FORM_LISTS = ['project-classifications', 'strategic-objectives-for-workspace'];
  /** Opens one of the three edit screens a person outside the workspace can reach. */
  const SCREENS = {
    'the project page drawer': (r: Record<string, unknown>, p = project) => {
      const s = start(ProjectDetailComponent, r, { id: p.id });
      s.c.openEditForm();
      s.refresh();
      s.refresh();
      return s;
    },
    'the project form page': (r: Record<string, unknown>, p = project) => start(ProjectFormComponent, r, { id: p.id }),
    'the My Projects drawer': (r: Record<string, unknown>, p = project) => {
      const s = start(MyProjectsComponent, r);
      s.c.openEditDrawer({ project: { id: p.id } } as never);
      s.refresh();
      s.refresh();
      return s;
    },
  };

  for (const [name, open] of Object.entries(SCREENS)) {
    it(`${name}: a manager who is not on the Project Managers list asks no workspace route and keeps the objective`, async () => {
      const { api, host, fixture, refresh } = open(routes(['u-other']));
      await fixture.whenStable();   // ngModel hands the field its value a microtask later
      refresh();
      expect(workspaceReads(api)).toEqual([]);
      expect(asked(api, `/projects/${project.id}/project-managers`)).toBe(1);
      expect(asked(api, `/projects/${project.id}/calendar`)).toBe(1);
      expect(workspaceLinks(host)).toEqual([]);
      const objective = [...host.querySelectorAll<HTMLSelectElement>('app-strategic-objective-select select')].at(-1)!;
      expect(objective.value).toBe(project.strategicObjectiveId!);
      expect(objective.disabled).toBeTrue();
    });

    it(`${name}: on the Project Managers list the form's two lists are offered, and only those`, () => {
      const { api, host } = open(routes(['u-other', ME.toUpperCase()]));
      const reads = workspaceReads(api);
      expect(FORM_LISTS.filter(l => reads.some(u => u.includes(l)))).toEqual(FORM_LISTS);
      expect(reads.filter(u => !FORM_LISTS.some(l => u.includes(l)))).toEqual([]);
      const objective = [...host.querySelectorAll<HTMLSelectElement>('app-strategic-objective-select select')].at(-1)!;
      expect(objective.disabled).toBeFalse();
      expect(objective.options.length).toBeGreaterThan(2);
    });

    it(`${name}: with the workspace in the list, the project's routes and the form's two lists`, () => {
      const { api } = open(routes(['u-other'], { ...project, inWorkspaceList: undefined }));
      expect(workspaceReads(api).filter(u => !FORM_LISTS.some(l => u.includes(l)))).toEqual([]);
      expect(asked(api, `/projects/${project.id}/project-managers`)).toBe(1);
    });
  }

  it('the form page asks nothing it would be refused for somebody who cannot edit the project', () => {
    const { api, host } = SCREENS['the project form page'](routes(['u-other'], { ...project, canManage: false }));
    expect(workspaceReads(api)).toEqual([]);
    expect(asked(api, '/project-managers')).toBe(0);
    expect(host.querySelector<HTMLInputElement>('#pfPM')!.value).toBe(project.projectManagerName);
  });

  it('the project page: no workspace link, back to My Projects', () => {
    const { host, c } = start(ProjectDetailComponent, routes([]), { id: project.id });
    expect(workspaceLinks(host)).toEqual([]);
    expect(texts(host, '.wd-merged-header__actions a')[0]).toBe('Back to My Projects');
    expect(c.breadcrumbItems.slice(0, 2)).toEqual([{ label: 'My Projects', route: '/projects/my' }, { label: project.workspaceTitle }]);
  });

  it('the milestone page and the risk form: through the project', () => {
    const m = API_MILESTONES[0];
    const { api, host } = start(MilestoneDetailComponent, { ...routes([]), [`/milestones/${m['id']}`]: m }, { projectId: project.id, milestoneId: String(m['id']) });
    expect(asked(api, `/projects/${project.id}/calendar`)).toBe(1);
    expect(asked(api, `/projects/${project.id}/assignable-users`)).toBe(1);
    expect(workspaceReads(api)).toEqual([]);
    expect(workspaceLinks(host)).toEqual([]);
    TestBed.resetTestingModule();
    const risk = start(RiskFormComponent, {}, {}, c => { c.projectId = project.id; });
    expect(asked(risk.api, `/projects/${project.id}/assignable-users`)).toBe(1);
    expect(workspaceReads(risk.api)).toEqual([]);
  });
});

describe('Who creates a top-level workspace (SW-2b)', () => {
  const NEW = /New Workspace|Create First Workspace/;
  const buttons = (flag: boolean | undefined, granted?: string[]) => {
    const api = provideApi({ '/workspaces/summary': { totalWorkspaces: 0, canCreateTopLevelWorkspace: flag } }, {}, granted);
    TestBed.configureTestingModule({ providers: api.providers });
    const f = TestBed.createComponent(WorkspaceListComponent);
    f.detectChanges();
    f.detectChanges();
    const found = texts(f.nativeElement, 'button').filter(t => NEW.test(t));
    f.destroy();
    TestBed.resetTestingModule();
    return found;
  };

  it('both buttons follow the server\'s flag and Workspaces.Create', () => {
    expect(buttons(true)).toEqual(['New Workspace', 'Create First Workspace']);
    expect(buttons(undefined)).toEqual([]);
    expect(buttons(true, ['Workspaces.View'])).toEqual([]);
  });

  it('/workspaces/new follows it too', async () => {
    const go = async (flag: boolean | undefined) => {
      TestBed.configureTestingModule({ providers: provideApi({ '/workspaces/summary': { canCreateTopLevelWorkspace: flag } }).providers });
      const answer = await new Promise(resolve => TestBed.runInInjectionContext(() =>
        (topLevelWorkspaceGuard({} as never, {} as RouterStateSnapshot) as ReturnType<typeof of>).subscribe(resolve)));
      TestBed.resetTestingModule();
      return answer instanceof UrlTree ? answer.toString() : answer;
    };
    expect(await go(true)).toBeTrue();
    expect(await go(undefined)).toBe('/access-denied?reason=insufficient-permissions');
  });
});

describe('workspace-list-access.util (SW-2b)', () => {
  it('in the list unless the record says otherwise', () => {
    expect([{}, { inWorkspaceList: undefined }, { canOpenWorkspace: true }, { viaProjectRole: false }].map(isInWorkspaceList)).toEqual([true, true, true, true]);
    expect([{ inWorkspaceList: false }, { canOpenWorkspace: false }, { viaProjectRole: true }].map(isInWorkspaceList)).toEqual([false, false, false]);
  });

  it('the form lists: the workspace list or the Project Managers list, never through a project role in a private workspace', () => {
    const list = [{ userId: 'ABC' }];
    expect(canReadWorkspaceFormLists({}, null, null)).toBeTrue();
    expect(canReadWorkspaceFormLists({ inWorkspaceList: false }, list, 'abc')).toBeTrue();
    expect(canReadWorkspaceFormLists({ inWorkspaceList: false }, list, 'x')).toBeFalse();
    expect(canReadWorkspaceFormLists({ inWorkspaceList: false }, null, 'abc')).toBeFalse();
    expect(canReadWorkspaceFormLists({ inWorkspaceList: false }, list, null)).toBeFalse();
    expect(canReadWorkspaceFormLists({ inWorkspaceList: false, canOpenWorkspace: false }, list, 'abc')).toBeFalse();
  });
});
