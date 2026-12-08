import { ComponentFixture, TestBed } from '@angular/core/testing';

import { GanttItemFormComponent, ItemFormInitial } from './gantt-item-form.component';
import { ProjectResponse } from '../../../models/project.models';
import { MilestoneResponse } from '../../../models/milestone.models';
import { ActionItem, ActionSource, ActionStatus } from '../../../../../core/models/action-item.model';

const project = {
  id: 'P1', projectCode: 'PRJ-2030-001', name: 'Campus network', workspaceId: 'W1', workspaceTitle: 'DS',
  plannedStartDate: '2030-06-03T00:00:00', plannedEndDate: '2030-06-28T00:00:00', statusLabel: 'Active',
  canManage: true, canManageItems: true, plannedDatesFrozen: false, canOpenWorkspace: true, hasBaseline: false,
} as unknown as ProjectResponse;

const milestone = (id: string, over: Partial<MilestoneResponse> = {}): MilestoneResponse => ({
  id, milestoneCode: 'MS-' + id, name: 'Design ' + id, projectId: 'P1', sequenceOrder: 1,
  plannedStartDate: '2030-06-03T00:00:00', plannedDueDate: '2030-06-14T00:00:00', isDeadlineFixed: false,
  phaseLabel: 'No phase', isGate: false, isKeyMilestone: false, status: 'notStarted', completionPercentage: 0,
  createdAt: '2030-01-01T00:00:00', statusLabel: 'Not Started', canDelete: false, ...over,
} as MilestoneResponse);

const MILESTONES = [milestone('M1'), milestone('M2'), milestone('G', { name: 'General', isGeneral: true })];

// WO-2026-12 F-5: "ProjectMilestone is set when an item is created inside a named milestone
// from the Gantt, unless the user chose otherwise."
describe('GanttItemFormComponent — action source (WO-2026-12 F-5)', () => {
  let fixture: ComponentFixture<GanttItemFormComponent>;
  let cmp: GanttItemFormComponent;

  function create(initial: ItemFormInitial | null, item: ActionItem | null = null): void {
    fixture = TestBed.createComponent(GanttItemFormComponent);
    fixture.componentRef.setInput('project', project);
    fixture.componentRef.setInput('milestones', MILESTONES);
    fixture.componentRef.setInput('initial', initial);
    fixture.componentRef.setInput('item', item);
    cmp = fixture.componentInstance;
    fixture.detectChanges();
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [GanttItemFormComponent] }).compileComponents();
  });

  it('a new item inside a named milestone starts as Project milestone and posts it', () => {
    create({ milestoneId: 'M1', startDate: null, dueDate: '2030-06-07' });
    expect(cmp.source()).toBe(ActionSource.ProjectMilestone);
    expect(cmp.createPayload().source).toBe(ActionSource.ProjectMilestone);
    const select = (fixture.nativeElement as HTMLElement).querySelector<HTMLSelectElement>('#gi-source-type')!;
    expect(select.value).toBe(String(ActionSource.ProjectMilestone));
  });

  it('a new item in the General milestone or none starts Manual (nothing sent)', () => {
    create({ milestoneId: 'G', startDate: null, dueDate: '2030-06-07' });
    expect(cmp.source()).toBe(ActionSource.Manual);
    expect(cmp.createPayload().source).toBeUndefined();
    create({ milestoneId: null, startDate: null, dueDate: '2030-06-07' });
    expect(cmp.source()).toBe(ActionSource.Manual);
  });

  it('follows the milestone choice until the user picks a source', () => {
    create({ milestoneId: 'M1', startDate: null, dueDate: '2030-06-07' });
    cmp.milestoneId.set('G');
    fixture.detectChanges();
    expect(cmp.source()).toBe(ActionSource.Manual);
    cmp.milestoneId.set('M2');
    fixture.detectChanges();
    expect(cmp.source()).toBe(ActionSource.ProjectMilestone);

    // "unless the user chose otherwise"
    cmp.chooseSource(ActionSource.Meeting);
    cmp.milestoneId.set('M1');
    fixture.detectChanges();
    expect(cmp.source()).toBe(ActionSource.Meeting);
    cmp.chooseSource(ActionSource.Manual);
    cmp.milestoneId.set('M2');
    fixture.detectChanges();
    expect(cmp.source()).toBe(ActionSource.Manual);
    expect(cmp.createPayload().source).toBeUndefined();
  });

  it('an existing item keeps its stored source, whatever its milestone, and sends only changes', () => {
    const stored = {
      id: 'A1', actionId: 'ACT-1', title: 'Item', description: '', milestoneId: 'M1', status: 'toDo', statusCode: ActionStatus.ToDo,
      priorityCode: 2, startDate: null, dueDate: '2030-06-07T00:00:00.000Z', progress: 0, isStandalone: false,
      assignees: [{ userId: 'u1', fullName: 'Una', email: 'u1@ku' }], tags: [],
      source: 'manual', sourceCode: ActionSource.Manual, sourceLabel: 'Manual',
    } as unknown as ActionItem;
    create(null, stored);
    expect(cmp.source()).toBe(ActionSource.Manual, 'an item from before F-5 stays Manual in a named milestone');
    expect(cmp.updatePayload()).toEqual({});

    cmp.chooseSource(ActionSource.Email);
    cmp.sourceReference.set('RE: cabling');
    expect(cmp.updatePayload()).toEqual({ source: ActionSource.Email, sourceReference: 'RE: cabling' });
  });
});
