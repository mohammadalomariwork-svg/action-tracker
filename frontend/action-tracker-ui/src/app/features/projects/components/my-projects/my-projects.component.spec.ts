import { HttpRequest } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';

import { provideApi } from '../../../../shared/testing/api-responder';
import { f6 } from '../../../../shared/testing/f6-fixtures';
import { ProjectResponse } from '../../models/project.models';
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
