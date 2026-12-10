import { HttpRequest } from '@angular/common/http';
import { ChangeDetectorRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';

import { provideApi } from '../../../../shared/testing/api-responder';
import { f6 } from '../../../../shared/testing/f6-fixtures';
import { ProjectResponse, ProjectType } from '../../models/project.models';
import { st2 } from '../../../../shared/testing/st2-fixtures';
import { StrategicObjectiveSelectComponent } from '../../../../shared/components/strategic-objective-select/strategic-objective-select.component';
import { MyProjectsComponent } from './my-projects.component';

/**
 * WO-2026-12 F-6 step 2: what the My Projects drawers send for the owning org unit. The edit drawer sends it only when
 * it changed (a PUT without it keeps the stored unit), the create drawer only a chosen unit, and a new project starts
 * with none. Rule-removal checks of step 2 found these three unguarded.
 */
describe('MyProjectsComponent — owning org unit (WO-2026-12 F-6)', () => {
  const OU = f6().orgUnits;

  function setup(project: ProjectResponse) {
    const api = provideApi({ [`/projects/${project.id}`]: project, '/people': f6().projectPeople, '/calendar': null });
    TestBed.configureTestingModule({ imports: [MyProjectsComponent], providers: api.providers });
    const fixture = TestBed.createComponent(MyProjectsComponent);
    fixture.detectChanges();
    return { c: fixture.componentInstance, requests: api.requests };
  }
  const last = (requests: HttpRequest<unknown>[], method: string) =>
    [...requests].reverse().find(r => r.method === method && /\/projects(\/[^/?]+)?$/.test(r.url))?.body as Record<string, unknown> | undefined;
  const ownerKeys = (body: Record<string, unknown> | undefined) => Object.keys(body ?? {}).filter(k => /ownerOrgUnit/i.test(k)).sort();

  it('the edit drawer sends the unit only when it changed — an id, or a clear', () => {
    const p = f6().projectOwned;
    const { c, requests } = setup(p);
    const save = (value: string | null) => {
      const before = requests.length;
      c.openEditDrawer({ project: { id: p.id } } as never);
      expect(c.editForm.value.ownerOrgUnitId).withContext('the stored unit is chosen').toBe(p.ownerOrgUnitId!);
      c.editForm.patchValue({ ownerOrgUnitId: value });
      (c as unknown as { doEditUpdate(v: unknown): void }).doEditUpdate(c.editForm.getRawValue());
      const put = last(requests.slice(before), 'PUT');
      expect(put).withContext('a PUT was sent').toBeDefined();
      return put;
    };
    expect(ownerKeys(save(p.ownerOrgUnitId!))).withContext('unchanged').toEqual([]);
    expect(ownerKeys(save(p.ownerOrgUnitId!.toUpperCase()))).withContext('the same id in another case').toEqual([]);
    const moved = save(OU[1].id);
    expect(ownerKeys(moved)).toEqual(['ownerOrgUnitId']);
    expect(moved!['ownerOrgUnitId']).toBe(OU[1].id);
    const cleared = save(null);
    expect(ownerKeys(cleared)).toEqual(['clearOwnerOrgUnit']);
    expect(cleared!['clearOwnerOrgUnit']).toBeTrue();
  });

  it('the create drawer sends a unit only when one was chosen, and every new project starts with none', () => {
    const { c, requests } = setup(f6().projectNoOwner);
    const create = (value: string | null) => {
      const before = requests.length;
      c.openCreateDrawer();
      expect(c.createForm.value.ownerOrgUnitId).withContext('a new project starts with no unit').toBeNull();
      c.createForm.patchValue({ workspaceId: 'ws-1' });
      c.createForm.patchValue({ name: 'New project', projectManagerUserId: 'u-lead', plannedStartDate: '2031-01-06', plannedEndDate: '2031-06-27',
        ownerOrgUnitId: value });
      c.createPeople = { ...c.createPeople, sponsors: [{ userId: 'u-sponsor', fullName: 'Sponsor' }] };
      c.onDrawerSubmit();
      const post = last(requests.slice(before), 'POST');
      expect(post).withContext('a POST was sent').toBeDefined();
      return post;
    };
    expect(ownerKeys(create(null))).withContext('none chosen').toEqual([]);
    const chosen = create(OU[2].id);
    expect(ownerKeys(chosen)).toEqual(['ownerOrgUnitId']);
    expect(chosen!['ownerOrgUnitId']).toBe(OU[2].id);
    c.openCreateDrawer();
    expect(c.createForm.value.ownerOrgUnitId).withContext('after a project with a unit').toBeNull();
  });
});

/**
 * WO-2026-15 ST-2: both My Projects drawers host the shared objective field — the chosen workspace (create) or the
 * project's (edit), the project's current objective, locked for a project-role-only caller, "Required" once Save was
 * tried. The edit drawer sends an unchanged archived objective back as it is and, like the other three screens, saves
 * no strategic project without an objective; the create drawer starts a new workspace without one.
 */
describe('MyProjectsComponent — strategic objective field (WO-2026-15 ST-2)', () => {
  const WS = st2().workspaceId;

  function setup(project: ProjectResponse) {
    const api = provideApi({
      [`/strategic-objectives-for-workspace/${WS}`]: st2().objectiveOptions,
      [`/projects/${project.id}`]: project,
      '/people': f6().projectPeople,
      '/calendar': null,
    });
    TestBed.configureTestingModule({ imports: [MyProjectsComponent], providers: api.providers });
    const fixture = TestBed.createComponent(MyProjectsComponent);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    /** The page is OnPush: a change made from the spec is drawn after markForCheck. */
    const refresh = () => { fixture.debugElement.injector.get(ChangeDetectorRef).markForCheck(); fixture.detectChanges(); };
    const fields = () => fixture.debugElement.queryAll(By.directive(StrategicObjectiveSelectComponent))
      .map(d => d.componentInstance as StrategicObjectiveSelectComponent);
    const field = (inputId: string) => fields().find(f => f.inputId() === inputId);
    const select = (inputId: string) => host.querySelector<HTMLSelectElement>(`#${inputId}`)!;
    const choose = (inputId: string, value: string) => {
      select(inputId).value = value;
      select(inputId).dispatchEvent(new Event('change'));
      refresh();
    };
    return { c: fixture.componentInstance, host, requests: api.requests, refresh, field, select, choose };
  }
  const objectiveReads = (requests: HttpRequest<unknown>[]) => requests.filter(r => r.url.includes('strategic-objectives-for-workspace'));
  const lastSave = (requests: HttpRequest<unknown>[], method: string) =>
    [...requests].reverse().find(r => r.method === method && /\/projects(\/[^/?]+)?$/.test(r.url))?.body as Record<string, unknown> | undefined;
  const text = (n: Element | null | undefined) => (n?.textContent ?? '').replace(/\s+/g, ' ').trim();

  it("edit drawer: the project's workspace and current objective; an archived one stays selected and is sent back unchanged", () => {
    const p = st2().projectArchivedObjective;
    const { c, requests, refresh, field, select } = setup(p);
    c.openEditDrawer({ project: { id: p.id } } as never);
    refresh();
    const f = field('editObjective')!;
    expect(f).withContext('the shared objective field').toBeTruthy();
    expect(f.workspaceId()).toBe(p.workspaceId);
    expect(f.current()).toEqual(jasmine.objectContaining({ id: p.strategicObjectiveId!, planArchived: true }));
    expect(f.locked()).toBeFalse();
    expect(f.showErrors()).toBeFalse();
    expect(objectiveReads(requests).length).toBe(1);
    expect(text(select('editObjective').selectedOptions[0])).toBe('Grow external research income (archived strategy)');

    const before = requests.length;
    (c as unknown as { doEditUpdate(v: unknown): void }).doEditUpdate(c.editForm.getRawValue());
    expect(lastSave(requests.slice(before), 'PUT')?.['strategicObjectiveId']).toBe(p.strategicObjectiveId);
  });

  it('edit drawer: locks the field for a caller who reaches the project only through a project role — no list is read', () => {
    const p = st2().projectViaRole;
    const { c, requests, refresh, field, select } = setup(p);
    c.openEditDrawer({ project: { id: p.id } } as never);
    refresh();
    expect(field('editObjective')!.locked()).toBeTrue();
    expect(objectiveReads(requests)).toEqual([]);
    expect(select('editObjective').disabled).toBeTrue();
  });

  it('edit drawer: saves no strategic project without an objective, and says "Required"', () => {
    const p = st2().projectActiveObjective;
    const { c, host, requests, refresh, field, choose } = setup(p);
    c.openEditDrawer({ project: { id: p.id } } as never);
    refresh();
    choose('editObjective', '');
    expect(c.editForm.value.strategicObjectiveId).toBeNull();
    const before = requests.length;
    c.onEditSubmit();
    refresh();
    expect(lastSave(requests.slice(before), 'PUT')).toBeUndefined();
    expect(field('editObjective')!.showErrors()).toBeTrue();
    expect(text(host.querySelector('#editObjective-error'))).toBe('Required for strategic projects.');
  });

  it("create drawer: the chosen workspace's objectives; a new workspace starts without one; Required before the save", () => {
    const { c, host, requests, refresh, field, choose } = setup(st2().projectOperational);
    c.openCreateDrawer();
    c.createForm.patchValue({ projectType: ProjectType.Strategic });
    c.createForm.patchValue({ workspaceId: WS });
    refresh();
    expect(field('mpObjective')!.workspaceId()).toBe(WS);
    expect(field('mpObjective')!.current()).toBeNull();

    choose('mpObjective', st2().objectiveOptions[1].id);
    expect(c.createForm.value.strategicObjectiveId).toBe(st2().objectiveOptions[1].id);
    c.createForm.patchValue({ workspaceId: 'ws-other' });
    expect(c.createForm.value.strategicObjectiveId).withContext('cleared on a workspace change').toBeNull();
    c.createForm.patchValue({ workspaceId: WS });
    refresh();

    c.createForm.patchValue({ name: 'New project', projectManagerUserId: 'u-lead', plannedStartDate: '2031-01-06', plannedEndDate: '2031-06-27' });
    c.createPeople = { ...c.createPeople, sponsors: [{ userId: 'u-sponsor', fullName: 'Sponsor' }] };
    const before = requests.length;
    c.onDrawerSubmit();
    refresh();
    expect(lastSave(requests.slice(before), 'POST')).toBeUndefined();
    expect(text(host.querySelector('#mpObjective-error'))).toBe('Required for strategic projects.');

    choose('mpObjective', st2().objectiveOptions[0].id);
    c.onDrawerSubmit();
    expect(lastSave(requests.slice(before), 'POST')?.['strategicObjectiveId']).toBe(st2().objectiveOptions[0].id);
  });
});
