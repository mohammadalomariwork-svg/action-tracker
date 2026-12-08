import { HttpRequest } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';

import { provideApi } from '../../../../shared/testing/api-responder';
import { f6 } from '../../../../shared/testing/f6-fixtures';
import { ProjectResponse } from '../../models/project.models';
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
