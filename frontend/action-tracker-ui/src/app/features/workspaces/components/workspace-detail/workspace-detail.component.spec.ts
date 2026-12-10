import { HttpRequest } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';

import { ActionItem } from '../../../../core/models/action-item.model';
import { API_ACTION_ITEMS } from '../../../../shared/testing/api-fixtures';
import { provideApi } from '../../../../shared/testing/api-responder';
import { f6 } from '../../../../shared/testing/f6-fixtures';
import { MilestoneDetailComponent } from '../../../projects/components/milestone-detail/milestone-detail.component';
import { WorkspaceDetailComponent } from './workspace-detail.component';
import { Workspace } from '../../models/workspace.model';
import { ProjectType } from '../../../projects/models/project.models';
import { st2 } from '../../../../shared/testing/st2-fixtures';
import { StrategicObjectiveSelectComponent } from '../../../../shared/components/strategic-objective-select/strategic-objective-select.component';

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

/**
 * WO-2026-15 ST-2: the workspace page's read-only summary lists every linked strategy with the archived mark, and its
 * project drawer hosts the shared objective field — this workspace, the edited project's current objective (none for
 * a new project), "Required" once Save was tried — and sends an unchanged archived objective back as it is.
 */
describe('WorkspaceDetailComponent — strategies and the strategic objective field (WO-2026-15 ST-2)', () => {
  const WS = st2().workspaceId;

  async function render(workspace: Workspace = st2().workspaceManaged) {
    const api = provideApi({
      [`/strategic-objectives-for-workspace/${WS}`]: st2().objectiveOptions,
      [`/workspaces/${WS}`]: workspace,
      '/people': f6().projectPeople,
    }, { id: WS });
    TestBed.configureTestingModule({ providers: api.providers });
    const fixture = TestBed.createComponent(WorkspaceDetailComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    const settle = async () => { fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges(); };
    const field = () => fixture.debugElement.query(By.directive(StrategicObjectiveSelectComponent))
      ?.componentInstance as StrategicObjectiveSelectComponent | undefined;
    const select = () => host.querySelector<HTMLSelectElement>('#prjObjective')!;
    return { c: fixture.componentInstance, host, requests: api.requests, settle, field, select };
  }
  const lastSave = (requests: HttpRequest<unknown>[], method: string) =>
    [...requests].reverse().find(r => r.method === method && /\/projects(\/[^/?]+)?$/.test(r.url))?.body as Record<string, unknown> | undefined;
  const text = (n: Element | null | undefined) => (n?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const doSave = (c: WorkspaceDetailComponent) => (c as unknown as { doSaveProject(): void }).doSaveProject();

  it('lists every linked strategy in the summary, in link order, with the archived mark', async () => {
    const { host } = await render();
    const items = [...host.querySelectorAll('#wd-strategies li')];
    // Each line's parts sit apart by the flex gap, not by text.
    expect(items.map(li => [...li.children].map(c => text(c)).filter(Boolean).join(' '))).toEqual(
      ['Digital Strategy 2026–2028', 'Research Plan 2023–2025 Archived', 'Student Experience 2027–2029']);
    expect(text(host.querySelector('#wd-strategies')!.closest('.wd-detail-item')!.querySelector('.wd-detail-label'))).toBe('Strategies');
  });

  it('says so when no strategy is linked, and names one strategy in the singular', async () => {
    const { host } = await render(st2().workspaceNoStrategies);
    expect(host.querySelector('#wd-strategies')).toBeNull();
    TestBed.resetTestingModule();
    const one = await render(st2().workspaceArchivedOnly);
    expect(one.host.querySelectorAll('#wd-strategies li').length).toBe(1);
    expect(text(one.host.querySelector('#wd-strategies')!.closest('.wd-detail-item')!.querySelector('.wd-detail-label'))).toBe('Strategy');
  });

  it("edit: this workspace and the project's current objective; an archived one stays selected and is sent back unchanged", async () => {
    const p = st2().projectArchivedObjective;
    const { c, requests, settle, field, select } = await render();
    c.openEditProjectForm(p);
    await settle();
    const f = field()!;
    expect(f).withContext('the shared objective field').toBeTruthy();
    expect(f.workspaceId()).toBe(WS);
    expect(f.current()).toEqual(jasmine.objectContaining({ id: p.strategicObjectiveId!, planArchived: true }));
    expect(f.showErrors()).toBeFalse();
    expect(select().value).toBe(p.strategicObjectiveId!);
    expect(text(select().selectedOptions[0])).toBe('Grow external research income (archived strategy)');

    const before = requests.length;
    doSave(c);
    expect(lastSave(requests.slice(before), 'PUT')?.['strategicObjectiveId']).toBe(p.strategicObjectiveId);
  });

  it('new project: no current objective (also right after editing one), and "Required" once Save was tried', async () => {
    const { c, host, requests, settle, field } = await render();
    c.openEditProjectForm(st2().projectArchivedObjective);
    await settle();
    c.openNewProjectForm();
    c.projectForm.projectType = ProjectType.Strategic;
    await settle();
    expect(field()!.current()).toBeNull();
    expect([...host.querySelectorAll('#prjObjective option')].map(o => (o as HTMLOptionElement).value))
      .not.toContain(st2().projectArchivedObjective.strategicObjectiveId!);

    Object.assign(c.projectForm, { name: 'New project', projectManagerUserId: 'u-lead', plannedStartDate: '2031-01-06', plannedEndDate: '2031-06-27' });
    c.projectPeople = { ...c.projectPeople, sponsors: [{ userId: 'u-sponsor', fullName: 'Sponsor' }] };
    c.projectPeopleLoading = false;
    const before = requests.length;
    c.saveProject();
    await settle();
    expect(lastSave(requests.slice(before), 'POST')).toBeUndefined();
    expect(field()!.showErrors()).toBeTrue();
    expect(text(host.querySelector('#prjObjective-error'))).toBe('Required for strategic projects.');

    const d1 = st2().objectiveOptions[0].id;
    const select = host.querySelector<HTMLSelectElement>('#prjObjective')!;
    select.value = d1;
    select.dispatchEvent(new Event('change'));
    await settle();
    c.saveProject();
    expect(lastSave(requests.slice(before), 'POST')?.['strategicObjectiveId']).toBe(d1);
  });
});
