import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';

import { ProjectGanttComponent } from './project-gantt.component';
import { MilestoneService } from '../../services/milestone.service';
import { ActionItemService } from '../../../../core/services/action-item.service';
import { ProjectResponse } from '../../models/project.models';
import { MilestoneResponse, MilestoneStatus } from '../../models/milestone.models';
import { ActionItem, ActionItemFilter } from '../../../../core/models/action-item.model';

const project = {
  id: 'P1', projectCode: 'PRJ-2030-001', name: 'Campus network', workspaceId: 'W1', workspaceTitle: 'DS',
  plannedStartDate: '2030-06-03T00:00:00', plannedEndDate: '2030-07-05T00:00:00', statusLabel: 'Draft',
} as unknown as ProjectResponse;

const milestone = (over: Partial<MilestoneResponse>): MilestoneResponse => ({
  id: 'M1', milestoneCode: 'MS-1', name: 'Design', projectId: 'P1', sequenceOrder: 1,
  plannedStartDate: '2030-06-03T00:00:00', plannedDueDate: '2030-06-21T00:00:00', isDeadlineFixed: false,
  phaseLabel: 'No phase', status: MilestoneStatus.NotStarted, completionPercentage: 0, createdAt: '2030-01-01T00:00:00',
  statusLabel: 'Not Started', canDelete: false, ...over,
});

const item = (id: string, over: Partial<ActionItem> = {}): ActionItem => ({
  id, actionId: 'ACT-' + id, title: 'Item ' + id, milestoneId: 'M1', status: 'toDo', statusLabel: 'To Do',
  startDate: '2030-06-03T00:00:00', dueDate: '2030-06-12T00:00:00', progress: 0, priorityLabel: 'Medium',
  assignees: [{ userId: 'u1', fullName: 'Una Assignee', email: 'u1@ku' }], subItemCount: 0, subItemDoneCount: 0,
  ...over,
} as unknown as ActionItem);

/** WO-2026-11 P-3 step 1: the Gantt moved out of the project page, loading every action item. */
describe('ProjectGanttComponent (WO-2026-11 P-3)', () => {
  let fixture: ComponentFixture<ProjectGanttComponent>;
  let actionSvc: jasmine.SpyObj<ActionItemService>;
  let host: HTMLElement;

  async function render(milestones: MilestoneResponse[], pages: ActionItem[][], totalCount?: number, fail = false): Promise<void> {
    const ms = jasmine.createSpyObj<MilestoneService>('MilestoneService', ['getByProject']);
    ms.getByProject.and.returnValue(fail ? throwError(() => new Error('500')) : of({ success: true, data: milestones } as any));
    actionSvc = jasmine.createSpyObj<ActionItemService>('ActionItemService', ['getAll']);
    const total = totalCount ?? pages.reduce((n, p) => n + p.length, 0);
    actionSvc.getAll.and.callFake((f: ActionItemFilter) =>
      of({ success: true, data: { items: pages[f.pageNumber - 1] ?? [], totalCount: total, pageNumber: f.pageNumber, pageSize: 100 } } as any));

    await TestBed.configureTestingModule({
      imports: [ProjectGanttComponent],
      providers: [
        provideRouter([]),
        { provide: MilestoneService, useValue: ms },
        { provide: ActionItemService, useValue: actionSvc },
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(ProjectGanttComponent);
    fixture.componentRef.setInput('project', project);
    fixture.componentRef.setInput('completionRate', 40);
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  const labels = (sel: string) => [...host.querySelectorAll(sel)].map(e => (e.textContent ?? '').replace(/\s+/g, ' ').trim());

  it('asks for the project items 100 at a time, in creation order, and loads every page', async () => {
    const pageOf = (from: number, n: number) => Array.from({ length: n }, (_, i) => item(`A${from + i}`));
    await render([milestone({})], [pageOf(0, 100), pageOf(100, 100), pageOf(200, 30)]);
    const asked = actionSvc.getAll.calls.allArgs().map(([f]) => f);
    expect(asked.map(f => f.pageNumber).sort()).toEqual([1, 2, 3]);
    expect(asked.every(f => f.projectId === 'P1' && f.pageSize === 100 && f.sortBy === 'createdAt' && !f.sortDescending)).toBeTrue();
    expect(host.querySelectorAll('.gantt-row--action').length).toBe(230);
    expect(host.querySelector('.pg-notice')).toBeNull();
  });

  it('draws the project bar, each milestone followed by its items in due-date order, and the items without a milestone', async () => {
    await render([milestone({ id: 'M2', name: 'Build', sequenceOrder: 2 }), milestone({})], [[
      item('B', { dueDate: '2030-06-20T00:00:00' }),
      item('A', { dueDate: '2030-06-10T00:00:00' }),
      item('C', { milestoneId: undefined, dueDate: '2030-06-15T00:00:00' }),
      item('D', { milestoneId: 'M2', dueDate: '2030-06-18T00:00:00' }),
    ]]);
    expect(labels('.gantt-label-col--project')).toEqual(['Campus network']);
    expect(labels('.gantt-row--milestone .gantt-link')).toEqual(['Design', 'Build']);   // sequence order
    const rows = [...host.querySelectorAll('.gantt-row--milestone, .gantt-row--action, .gantt-row--section-label')]
      .map(r => (r.querySelector(r.classList.contains('gantt-row--action') ? '.gantt-action-id' : '.gantt-label-col')?.textContent ?? '').trim());
    expect(rows).toEqual(['Design', 'ACT-A', 'ACT-B', 'Build', 'ACT-D', 'Standalone Actions', 'ACT-C']);
    expect(labels('.gantt-month')).toEqual(['May 30', 'Jun 30', 'Jul 30']);
  });

  it('positions bars as percentages of the range, as the project page did', async () => {
    await render([milestone({})], [[]]);
    const bar = host.querySelector('.gantt-bar--milestone') as HTMLElement;
    // Range 29 May – 10 Jul 2030 (42 days); Design 3 Jun – 21 Jun.
    expect(bar.style.left).toBe('11.9%');
    expect(bar.style.width).toBe('42.86%');
  });

  it('says when fewer items arrived than the server counted (no silent cut-off)', async () => {
    await render([milestone({})], [[item('A'), item('B')]], 3);
    const notice = host.querySelector('.pg-notice')?.textContent?.replace(/\s+/g, ' ') ?? '';
    expect(notice).toContain('Showing 2 of 3 action items');
    expect(host.querySelector('.pg-notice')?.getAttribute('role')).toBe('status');
  });

  it('says so when the chart cannot be loaded, instead of an empty chart', async () => {
    await render([], [[]], 0, true);
    expect(host.querySelector('.pg-notice--error')?.getAttribute('role')).toBe('alert');
    expect(host.textContent).not.toContain('No milestones or action items found.');
  });

  it('shows the tooltip with the item details on hover and hides it on leave', async () => {
    await render([milestone({})], [[item('A', { subItemCount: 5, subItemDoneCount: 3, actualStartDate: '2030-06-04T00:00:00' } as Partial<ActionItem>)]]);
    const bar = host.querySelector('.gantt-row--action .gantt-bar') as HTMLElement;
    bar.dispatchEvent(new MouseEvent('mouseenter', { clientX: 10, clientY: 10 }));
    fixture.detectChanges();
    const tip = host.querySelector('.gantt-tooltip')?.textContent?.replace(/\s+/g, ' ') ?? '';
    expect(tip).toContain('Item A');
    expect(tip).toContain('3 of 5 done');
    expect(tip).toContain('Actual start');
    expect(tip).toContain('Una Assignee');
    bar.dispatchEvent(new MouseEvent('mouseleave'));
    fixture.detectChanges();
    expect(host.querySelector('.gantt-tooltip')).toBeNull();
  });

  it('places the today line at the time of the load and keeps it there (no clock read on every check)', async () => {
    const now = spyOn(Date, 'now').and.returnValue(new Date('2030-06-19T12:00:00').getTime());   // 21.5 of the range's 42 days
    await render([milestone({})], [[]]);
    const line = (host.querySelector('.gantt-row--header .gantt-today') as HTMLElement).style.left;
    expect(parseFloat(line)).toBeCloseTo(21.5 / 42 * 100, 3);
    const atLoad = fixture.componentInstance.todayLeft;
    now.and.returnValue(new Date('2030-06-19T13:00:00').getTime());   // an hour later, same chart
    // Every change-detection pass reads the binding again: it must give the same value.
    expect(fixture.componentInstance.todayLeft).toBe(atLoad);
  });

  it('puts the project completion rate in the project bar tooltip', async () => {
    await render([], [[]]);
    (host.querySelector('.gantt-bar--project') as HTMLElement).dispatchEvent(new MouseEvent('mouseenter', { clientX: 10, clientY: 10 }));
    fixture.detectChanges();
    expect(host.querySelector('.gantt-tooltip')?.textContent).toContain('40%');
  });
});
