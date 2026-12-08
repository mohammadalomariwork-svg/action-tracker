import { HttpRequest } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';

import { ActionItem } from '../../../../core/models/action-item.model';
import { API_ACTION_ITEMS } from '../../../../shared/testing/api-fixtures';
import { provideApi } from '../../../../shared/testing/api-responder';
import { f6 } from '../../../../shared/testing/f6-fixtures';
import { MilestoneDetailComponent } from '../../../projects/components/milestone-detail/milestone-detail.component';
import { WorkspaceDetailComponent } from './workspace-detail.component';

const ITEMS = API_ACTION_ITEMS as unknown as ActionItem[];

// The workspace and the milestone page list and edit action items the same way.
for (const [name, page] of [['WorkspaceDetailComponent', WorkspaceDetailComponent], ['MilestoneDetailComponent', MilestoneDetailComponent]] as const) {
  describe(`${name} — reads the statuses and priorities the API sends`, () => {
    function create(): WorkspaceDetailComponent | MilestoneDetailComponent {
      TestBed.configureTestingModule({ providers: provideApi({}).providers });
      return TestBed.createComponent<WorkspaceDetailComponent | MilestoneDetailComponent>(page).componentInstance;
    }

    it('shows the planned end of an item flagged Overdue as late (the API flags it before its planned end)', () => {
      const c = create();
      expect(ITEMS[4].isOverdue).toBeTrue();
      expect(ITEMS.map(i => c.dueDateClass(i) === 'text-danger fw-semibold')).toEqual([false, false, false, false, true, false, false]);
    });

    it('colours the planned end of open items only — never Done, Deferred or Cancelled', () => {
      const c = create();
      const soon = ITEMS.map(i => ({ ...i, daysUntilDue: 1 }));
      expect(soon.map(i => c.dueDateClass(i))).toEqual(
        ['text-warning fw-semibold', 'text-warning fw-semibold', 'text-warning fw-semibold', '', 'text-danger fw-semibold', '', '']);
      const late = ITEMS.map(i => ({ ...i, daysUntilDue: -3, isOverdue: i.isOpen }));   // as the API sends them
      expect(late.map(i => c.dueDateClass(i))).toEqual(
        ['text-danger fw-semibold', 'text-danger fw-semibold', 'text-danger fw-semibold', '', 'text-danger fw-semibold', '', '']);
    });

    it('keeps each item in its own status and priority when it is edited', () => {
      const c = create();
      for (const item of ITEMS) {
        c.openEditActionForm(item);
        expect(c.actionForm.status).withContext(item.title).toBe(item.statusCode);
        expect(c.actionForm.priority).withContext(item.title).toBe(item.priorityCode);
        expect(c.editStatusOptions.some(o => o.label === item.statusLabel)).withContext(item.title).toBeTrue();
      }
      c.openNewActionForm();
      expect(c.editStatusOptions.length).withContext('a new item').toBe(5);
    });
  });
}

/**
 * WO-2026-12 F-6 step 2: what the workspace page's project drawer sends for the owning org unit — on edit only a change
 * (a PUT without it keeps the stored unit), on create only a chosen unit, and a new project starts with none, also
 * right after editing one that has a unit. Rule-removal checks of step 2 found these unguarded.
 */
describe('WorkspaceDetailComponent — owning org unit of the project drawer (WO-2026-12 F-6)', () => {
  const OU = f6().orgUnits;

  function create() {
    const api = provideApi({ [`/projects/${f6().projectOwned.id}`]: f6().projectOwned, '/people': f6().projectPeople });
    TestBed.configureTestingModule({ providers: api.providers });
    return { c: TestBed.createComponent(WorkspaceDetailComponent).componentInstance, requests: api.requests };
  }
  const last = (requests: HttpRequest<unknown>[], method: string) =>
    [...requests].reverse().find(r => r.method === method && /\/projects(\/[^/?]+)?$/.test(r.url))?.body as Record<string, unknown> | undefined;
  const ownerKeys = (body: Record<string, unknown> | undefined) => Object.keys(body ?? {}).filter(k => /ownerOrgUnit/i.test(k)).sort();
  const doSave = (c: WorkspaceDetailComponent) => (c as unknown as { doSaveProject(): void }).doSaveProject();

  it('edit sends the unit only when it changed — an id, or a clear', () => {
    const p = f6().projectOwned;
    const { c, requests } = create();
    const save = (value: string | null) => {
      const before = requests.length;
      c.openEditProjectForm(p);
      expect(c.projectForm.ownerOrgUnitId).withContext('the stored unit is chosen').toBe(p.ownerOrgUnitId!);
      c.projectForm.ownerOrgUnitId = value;
      doSave(c);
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

  it('create sends a unit only when one was chosen; a new project starts with none, also after editing one with a unit', () => {
    const { c, requests } = create();
    const createWith = (value: string | null) => {
      const before = requests.length;
      c.openEditProjectForm(f6().projectOwned);
      c.openNewProjectForm();
      expect(c.projectForm.ownerOrgUnitId).withContext('a new project starts with no unit').toBeNull();
      Object.assign(c.projectForm, { name: 'New project', projectManagerUserId: 'u-lead', plannedStartDate: '2031-01-06', plannedEndDate: '2031-06-27',
        ownerOrgUnitId: value });
      doSave(c);
      const post = last(requests.slice(before), 'POST');
      expect(post).withContext('a POST was sent').toBeDefined();
      return post;
    };
    expect(ownerKeys(createWith(null))).withContext('none chosen').toEqual([]);
    const chosen = createWith(OU[2].id);
    expect(ownerKeys(chosen)).toEqual(['ownerOrgUnitId']);
    expect(chosen!['ownerOrgUnitId']).toBe(OU[2].id);
  });
});
