import { HttpRequest } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';

import { provideApi } from '../../../../shared/testing/api-responder';
import { f6 } from '../../../../shared/testing/f6-fixtures';
import { By } from '@angular/platform-browser';
import { ProjectResponse, ProjectType } from '../../models/project.models';
import { st2 } from '../../../../shared/testing/st2-fixtures';
import { StrategicObjectiveSelectComponent } from '../../../../shared/components/strategic-objective-select/strategic-objective-select.component';
import { ProjectFormComponent } from './project-form.component';

/**
 * WO-2026-12 F-6 step 2: what the project form page sends for the owning org unit — on edit only a change (a PUT
 * without it keeps the stored unit), on create only a chosen unit. Rule-removal checks of step 2 found both unguarded.
 */
describe('ProjectFormComponent — owning org unit (WO-2026-12 F-6)', () => {
  const OU = f6().orgUnits;

  function setup(project: ProjectResponse | null) {
    const api = provideApi(project ? { [`/projects/${project.id}`]: project, '/people': f6().projectPeople, '/calendar': null } : { '/calendar': null },
      project ? { id: project.id } : {});
    TestBed.configureTestingModule({ imports: [ProjectFormComponent], providers: api.providers });
    spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
    const fixture = TestBed.createComponent(ProjectFormComponent);
    fixture.detectChanges();
    return { c: fixture.componentInstance, requests: api.requests };
  }
  const last = (requests: HttpRequest<unknown>[], method: string) =>
    [...requests].reverse().find(r => r.method === method && /\/projects(\/[^/?]+)?$/.test(r.url))?.body as Record<string, unknown> | undefined;
  const ownerKeys = (body: Record<string, unknown> | undefined) => Object.keys(body ?? {}).filter(k => /ownerOrgUnit/i.test(k)).sort();

  it('edit sends the unit only when it changed — an id, or a clear', () => {
    const p = f6().projectOwned;
    const { c, requests } = setup(p);
    expect(c.form.value.ownerOrgUnitId).withContext('the stored unit is chosen').toBe(p.ownerOrgUnitId!);
    const save = (value: string | null) => {
      const before = requests.length;
      c.form.patchValue({ ownerOrgUnitId: value });
      (c as unknown as { doUpdate(v: unknown): void }).doUpdate(c.form.getRawValue());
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

  it('create sends a unit only when one was chosen', () => {
    const { c, requests } = setup(null);
    expect(c.form.value.ownerOrgUnitId).withContext('a new project starts with no unit').toBeNull();
    const create = (value: string | null) => {
      const before = requests.length;
      c.form.patchValue({ selectedWorkspaceId: 'ws-1' });
      c.form.patchValue({ name: 'New project', projectManagerUserId: 'u-lead', plannedStartDate: '2031-01-06', plannedEndDate: '2031-06-27',
        ownerOrgUnitId: value });
      c.people = { ...c.people, sponsors: [{ userId: 'u-sponsor', fullName: 'Sponsor' }] };
      c.onSubmit();
      const post = last(requests.slice(before), 'POST');
      expect(post).withContext(`a POST was sent (${c.errorMessage ?? 'no message'})`).toBeDefined();
      return post;
    };
    expect(ownerKeys(create(null))).withContext('none chosen').toEqual([]);
    const chosen = create(OU[2].id);
    expect(ownerKeys(chosen)).toEqual(['ownerOrgUnitId']);
    expect(chosen!['ownerOrgUnitId']).toBe(OU[2].id);
  });
});

/**
 * WO-2026-15 ST-2: the project form page hosts the shared objective field — the chosen workspace (create) or the
 * project's (edit), the project's current objective, locked for a project-role-only caller, "Required" once Save was
 * tried — sends an unchanged archived objective back as it is, and starts a new workspace without an objective.
 */
describe('ProjectFormComponent — strategic objective field (WO-2026-15 ST-2)', () => {
  const WS = st2().workspaceId;

  function setup(project: ProjectResponse | null) {
    const routes: Record<string, unknown> = {
      [`/strategic-objectives-for-workspace/${WS}`]: st2().objectiveOptions,
      '/people': f6().projectPeople,
      '/calendar': null,
    };
    if (project) routes[`/projects/${project.id}`] = project;
    const api = provideApi(routes, project ? { id: project.id } : {});
    TestBed.configureTestingModule({ imports: [ProjectFormComponent], providers: api.providers });
    spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
    const fixture = TestBed.createComponent(ProjectFormComponent);
    fixture.detectChanges();
    fixture.detectChanges();
    const field = () => fixture.debugElement.query(By.directive(StrategicObjectiveSelectComponent))
      ?.componentInstance as StrategicObjectiveSelectComponent | undefined;
    const select = () => (fixture.nativeElement as HTMLElement).querySelector<HTMLSelectElement>('#pfSO')!;
    return { fixture, c: fixture.componentInstance, requests: api.requests, field, select };
  }
  const objectiveReads = (requests: HttpRequest<unknown>[]) => requests.filter(r => r.url.includes('strategic-objectives-for-workspace'));
  const lastSave = (requests: HttpRequest<unknown>[], method: string) =>
    [...requests].reverse().find(r => r.method === method && /\/projects(\/[^/?]+)?$/.test(r.url))?.body as Record<string, unknown> | undefined;
  const text = (n: Element | null | undefined) => (n?.textContent ?? '').replace(/\s+/g, ' ').trim();

  it("edit: hosts the field with the project's workspace and current objective; an archived one stays selected and is sent back unchanged", () => {
    const p = st2().projectArchivedObjective;
    const { c, field, select, requests } = setup(p);
    const f = field()!;
    expect(f).withContext('the shared objective field').toBeTruthy();
    expect(f.workspaceId()).toBe(p.workspaceId);
    expect(f.current()).toEqual(jasmine.objectContaining({ id: p.strategicObjectiveId!, planArchived: true }));
    expect(f.locked()).toBeFalse();
    expect(objectiveReads(requests).length).toBe(1);
    expect(select().value).toBe(p.strategicObjectiveId!);
    expect(text(select().selectedOptions[0])).toBe('Grow external research income (archived strategy)');

    const before = requests.length;
    (c as unknown as { doUpdate(v: unknown): void }).doUpdate(c.form.getRawValue());
    expect(lastSave(requests.slice(before), 'PUT')?.['strategicObjectiveId']).toBe(p.strategicObjectiveId);
  });

  it('edit: locks the field for a caller who reaches the project only through a project role — no list is read', () => {
    const { field, select, requests } = setup(st2().projectViaRole);
    expect(field()!.locked()).toBeTrue();
    expect(objectiveReads(requests)).toEqual([]);
    expect(select().disabled).toBeTrue();
  });

  it("create: offers the chosen workspace's objectives grouped by strategy, and a new workspace starts without one", () => {
    const { fixture, c, field, select, requests } = setup(null);
    c.form.patchValue({ projectType: ProjectType.Strategic });
    c.form.patchValue({ selectedWorkspaceId: WS });
    fixture.detectChanges();
    expect(field()!.workspaceId()).toBe(WS);
    expect(field()!.current()).toBeNull();
    expect([...select().querySelectorAll('optgroup')].map(g => g.label))
      .toEqual(['Digital Strategy 2026–2028', 'Student Experience 2027–2029']);

    const d3 = st2().objectiveOptions[2].id;
    select().value = d3;
    select().dispatchEvent(new Event('change'));
    expect(c.form.value.strategicObjectiveId).toBe(d3);

    c.form.patchValue({ selectedWorkspaceId: 'ws-other' });
    fixture.detectChanges();
    expect(c.form.value.strategicObjectiveId).withContext('cleared on a workspace change').toBeNull();
    c.form.patchValue({ selectedWorkspaceId: WS });
    fixture.detectChanges();
    expect(objectiveReads(requests).map(r => r.url.split('/').pop())).toEqual([WS, 'ws-other', WS]);
  });

  it('create: says "Required" once Save was tried without an objective and sends nothing; sends the one chosen', () => {
    const { fixture, c, select, requests } = setup(null);
    c.form.patchValue({ projectType: ProjectType.Strategic });
    c.form.patchValue({ selectedWorkspaceId: WS });
    c.form.patchValue({ name: 'New project', projectManagerUserId: 'u-lead', plannedStartDate: '2031-01-06', plannedEndDate: '2031-06-27' });
    c.people = { ...c.people, sponsors: [{ userId: 'u-sponsor', fullName: 'Sponsor' }] };
    fixture.detectChanges();

    const before = requests.length;
    c.onSubmit();
    fixture.detectChanges();
    expect(lastSave(requests.slice(before), 'POST')).toBeUndefined();
    expect(text((fixture.nativeElement as HTMLElement).querySelector('#pfSO-error'))).toBe('Required for strategic projects.');

    const d1 = st2().objectiveOptions[0].id;
    select().value = d1;
    select().dispatchEvent(new Event('change'));
    c.onSubmit();
    expect(lastSave(requests.slice(before), 'POST')?.['strategicObjectiveId']).toBe(d1);
  });
});
