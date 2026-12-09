import { Component, input, output, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { BehaviorSubject, of, throwError } from 'rxjs';

import { ProjectGanttComponent } from './project-gantt.component';
import { MilestoneService } from '../../services/milestone.service';
import { ActionItemService } from '../../../../core/services/action-item.service';
import { ProjectPeopleService } from '../../../../services/project-people.service';
import { WorkspaceCalendarService, toWorkspaceCalendarRules } from '../../../../services/workspace-calendar.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { ProjectResponse } from '../../models/project.models';
import { MilestoneResponse } from '../../models/milestone.models';
import { milestoneMarks } from './project-gantt.component';
import { ActionItem, ActionItemFilter, ActionStatus } from '../../../../core/models/action-item.model';
import { PlanningPeriodService } from '../../../../services/planning-period.service';
import { ProjectDependencyService } from '../../../../services/project-dependency.service';
import { ProjectPlanningPeriod } from '../../../../models/planning-period.model';
import { ProjectDependency, ProjectDependencyList } from '../../../../models/project-dependency.model';
// WO-2026-15 PC-1: a project response and its stats generated from the DTOs (apishape Pc1Fixtures).
import { pc1 } from '../../../../shared/testing/pc1-fixtures';

@Component({ selector: 'app-confirm-dialog', standalone: true, template: '' })
class StubConfirmDialogComponent {
  readonly title = input(''); readonly message = input(''); readonly confirmLabel = input(''); readonly cancelLabel = input('');
  readonly danger = input(false); readonly confirmed = output<boolean>();
  open(): void { /* stub */ }
}

const project = (over: Partial<ProjectResponse> = {}) => ({
  id: 'P1', projectCode: 'PRJ-2030-001', name: 'Campus network', workspaceId: 'W1', workspaceTitle: 'DS',
  plannedStartDate: '2030-06-03T00:00:00', plannedEndDate: '2030-06-28T00:00:00', statusLabel: 'Active',
  canManage: true, canManageItems: true, plannedDatesFrozen: false, canOpenWorkspace: true, hasBaseline: false, ...over,
} as unknown as ProjectResponse);

const milestone = (over: Partial<MilestoneResponse>): MilestoneResponse => ({
  id: 'M1', milestoneCode: 'MS-1', name: 'Design', projectId: 'P1', sequenceOrder: 1,
  plannedStartDate: '2030-06-03T00:00:00', plannedDueDate: '2030-06-14T00:00:00', isDeadlineFixed: false,
  phaseLabel: 'No phase', isGate: false, isKeyMilestone: false, status: 'notStarted', completionPercentage: 0, createdAt: '2030-01-01T00:00:00',
  statusLabel: 'Not Started', canDelete: false, ...over,
});

const item = (id: string, over: Partial<ActionItem> = {}): ActionItem => ({
  id, actionId: 'ACT-' + id, title: 'Item ' + id, milestoneId: 'M1', status: 'toDo', statusCode: ActionStatus.ToDo, statusLabel: 'To Do',
  startDate: '2030-06-03T00:00:00', dueDate: '2030-06-07T00:00:00', progress: 0, priorityLabel: 'Medium',
  assignees: [{ userId: 'u1', fullName: 'Una Assignee', email: 'u1@ku' }], subItemCount: 0, subItemDoneCount: 0,
  plannedDatesFrozen: false, canEdit: true, canWork: true, isDeleted: false, ...over,
} as unknown as ActionItem);

const day = (dow: string, working: boolean) => ({ dayOfWeek: dow, isWorkingDay: working, startTime: working ? '08:00:00' : null, endTime: working ? '17:00:00' : null });
const calendar = toWorkspaceCalendarRules({
  workspaceId: 'W1', workCalendarId: null, calendarId: 'K1', calendarName: 'KU Standard', timeZoneId: 'Asia/Dubai', isDefault: true,
  isInherited: true, from: '2030-01-01', to: '2031-12-31', exceptions: [],
  days: [day('sunday', false), day('monday', true), day('tuesday', true), day('wednesday', true), day('thursday', true), day('friday', true), day('saturday', false)],
} as any);

/** WO-2026-11 P-3: the Gantt — every item loaded, the project's calendar, and every control following a server flag. */
describe('ProjectGanttComponent (WO-2026-11 P-3)', () => {
  let fixture: ComponentFixture<ProjectGanttComponent>;
  let actionSvc: jasmine.SpyObj<ActionItemService>;
  let calendarSvc: jasmine.SpyObj<WorkspaceCalendarService>;
  let periodSvc: jasmine.SpyObj<PlanningPeriodService>;
  let latestDependencies: ReturnType<typeof signal<ProjectDependencyList | null>>;
  let host: HTMLElement;

  async function render(opts: {
    project?: ProjectResponse; milestones?: MilestoneResponse[]; pages?: ActionItem[][]; total?: number; fail?: boolean; denied?: string[];
    /** WO-2026-12 F-4 */
    periods?: ProjectPlanningPeriod[] | HttpErrorResponse; dependencies?: ProjectDependencyList | null;
  } = {}): Promise<void> {
    const pages = opts.pages ?? [[]];
    const ms = jasmine.createSpyObj<MilestoneService>('MilestoneService', ['getByProject', 'create', 'update']);
    ms.getByProject.and.returnValue(opts.fail ? throwError(() => new Error('500')) : of({ success: true, data: opts.milestones ?? [] } as any));
    actionSvc = jasmine.createSpyObj<ActionItemService>('ActionItemService', ['getAll', 'create', 'update']);
    const total = opts.total ?? pages.reduce((n, p) => n + p.length, 0);
    actionSvc.getAll.and.callFake((f: ActionItemFilter) =>
      of({ success: true, data: { items: pages[f.pageNumber - 1] ?? [], totalCount: total, pageNumber: f.pageNumber, pageSize: 100 } } as any));
    calendarSvc = jasmine.createSpyObj<WorkspaceCalendarService>('WorkspaceCalendarService', ['getViaProject', 'get']);
    calendarSvc.getViaProject.and.returnValue(of(calendar));
    const denied = new Set(opts.denied ?? []);
    periodSvc = jasmine.createSpyObj<PlanningPeriodService>('PlanningPeriodService', ['forProject']);
    periodSvc.forProject.and.returnValue(opts.periods instanceof HttpErrorResponse
      ? throwError(() => opts.periods)
      : of({ success: true, data: opts.periods ?? [] } as any));
    latestDependencies = signal<ProjectDependencyList | null>(opts.dependencies ?? null);

    await TestBed.configureTestingModule({
      imports: [ProjectGanttComponent],
      providers: [
        provideRouter([]),
        { provide: MilestoneService, useValue: ms },
        { provide: ActionItemService, useValue: actionSvc },
        { provide: WorkspaceCalendarService, useValue: calendarSvc },
        { provide: PlanningPeriodService, useValue: periodSvc },
        { provide: ProjectDependencyService, useValue: { latest: latestDependencies.asReadonly() } },
        { provide: ProjectPeopleService, useValue: { assignableUsers: () => of({ success: true, data: [] }) } },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['success', 'error', 'warning', 'info']) },
        { provide: PermissionStateService, useValue: {
          permissions$: new BehaviorSubject<unknown[]>([]),
          hasPermission: (area: string, action: string) => !denied.has(`${area}.${action}`),
        } },
      ],
    })
      .overrideComponent(ProjectGanttComponent, { remove: { imports: [ConfirmDialogComponent] }, add: { imports: [StubConfirmDialogComponent] } })
      .compileComponents();
    fixture = TestBed.createComponent(ProjectGanttComponent);
    fixture.componentRef.setInput('project', opts.project ?? project());
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  const text = (sel: string) => (host.querySelector(sel)?.textContent ?? '').replace(/\s+/g, ' ').trim();

  it('loads every item of the project 100 at a time and reads the calendar through the project', async () => {
    const pageOf = (from: number, n: number) => Array.from({ length: n }, (_, i) => item(`A${from + i}`));
    await render({ milestones: [milestone({})], pages: [pageOf(0, 100), pageOf(100, 100), pageOf(200, 5)] });
    const asked = actionSvc.getAll.calls.allArgs().map(([f]) => f);
    expect(asked.map(f => f.pageNumber).sort()).toEqual([1, 2, 3]);
    expect(asked.every(f => f.projectId === 'P1' && f.pageSize === 100 && f.sortBy === 'createdAt')).toBeTrue();
    expect(host.querySelectorAll('.gantt-row--action').length).toBe(205);
    expect(calendarSvc.getViaProject).toHaveBeenCalled();
    expect(calendarSvc.getViaProject.calls.mostRecent().args[0]).toBe('P1');
    expect(calendarSvc.get).not.toHaveBeenCalled();   // never a workspace route
  });

  it('draws a row per milestone (General like any other) with its items, and the items without one', async () => {
    await render({
      milestones: [milestone({ id: 'G', name: 'General', isGeneral: true, sequenceOrder: 3 }), milestone({})],
      pages: [[item('A'), item('B', { milestoneId: 'G' }), item('C', { milestoneId: null as any, subItemCount: 4, subItemDoneCount: 1 })]],
    });
    const names = [...host.querySelectorAll('.gantt-row--milestone .gantt-link')].map(e => e.textContent?.trim());
    expect(names).toEqual(['Design', 'General']);
    expect(host.querySelector('#pg-items-G .gantt-action-id')?.textContent).toBe('ACT-B');
    expect(text('.gantt-row--section-label')).toBe('Without a milestone');
    expect(host.querySelector('app-sub-item-count')).not.toBeNull();   // "1 of 4 done"
    expect(host.querySelectorAll('.gantt-nonworking').length).toBeGreaterThan(0);   // weekends shaded
  });

  it('says when fewer items arrived than the server counted, and when nothing could be loaded', async () => {
    await render({ milestones: [milestone({})], pages: [[item('A')]], total: 2 });
    expect(text('.pg-notice')).toContain('Showing 1 of 2 action items');
  });

  it('shows an error instead of an empty chart when the load fails', async () => {
    await render({ fail: true });
    expect(host.querySelector('.pg-notice--error')?.getAttribute('role')).toBe('alert');
    expect(host.querySelector('.pg-empty')).toBeNull();
  });

  it('offers the palette and drags only where the flags and policies allow it', async () => {
    await render({ milestones: [milestone({})], pages: [[item('A'), item('F', { plannedDatesFrozen: true })]] });
    expect(host.querySelector('#pg-add-milestone')).not.toBeNull();
    expect(host.querySelector('#pg-add-item')).not.toBeNull();
    expect(host.querySelector('[data-bar-key="m:M1"]')!.classList).toContain('is-draggable');
    expect(host.querySelector('[data-bar-key="i:A"]')!.classList).toContain('is-draggable');
    expect(host.querySelector('[data-bar-key="i:F"]')!.classList).not.toContain('is-draggable');   // plannedDatesFrozen
    expect(host.querySelectorAll('[data-bar-key="p:P1"] .gantt-handle').length).toBe(2);           // the project's ends
  });

  it('offers nothing to change on a closed project, and says why to a manager', async () => {
    await render({
      project: project({ canManageItems: false, plannedDatesFrozen: true, itemsLockedReason: 'This project is completed.' }),
      milestones: [milestone({})], pages: [[item('A', { plannedDatesFrozen: true })]],
    });
    expect(host.querySelector('#pg-add-milestone')).toBeNull();
    expect(host.querySelector('#pg-add-item')).toBeNull();
    expect(host.querySelectorAll('.is-draggable').length).toBe(0);
    expect(host.querySelectorAll('.gantt-handle').length).toBe(0);
    expect(text('.pg-notice--locked')).toContain('This project is completed.');
  });

  it('follows the permission policies on top of the flags', async () => {
    await render({ milestones: [milestone({})], pages: [[item('A')]], denied: ['Milestones.Create', 'ActionItems.Edit', 'Projects.Edit'] });
    expect(host.querySelector('#pg-add-milestone')).toBeNull();
    expect(host.querySelector('#pg-add-item')).not.toBeNull();
    expect(host.querySelector('[data-bar-key="i:A"]')!.classList).not.toContain('is-draggable');
    expect(host.querySelectorAll('[data-bar-key="p:P1"] .gantt-handle').length).toBe(0);
  });

  it('gives every bar a full description for screen readers', async () => {
    await render({ milestones: [milestone({ addedAfterBaseline: true })], pages: [[item('A', { subItemCount: 3, subItemDoneCount: 2 })]] });
    const label = host.querySelector('[data-bar-key="i:A"]')!.getAttribute('aria-label')!;
    expect(label).toContain('Action item ACT-A Item A');
    expect(label).toContain('planned Mon 3 Jun 2030 to Fri 7 Jun 2030, 5 working days');
    expect(label).toContain('sub-items 2 of 3 done');
    expect(host.querySelector('[data-bar-key="m:M1"]')!.getAttribute('aria-label')).toContain('added after approval');
  });

  // ── WO-2026-12 F-1: gates and key milestones ────────────────────────────────

  it('F-1: draws a gate as a diamond on its planned due day and marks a key milestone, in words too', async () => {
    await render({ milestones: [
      milestone({ id: 'G1', name: 'Gate one', isGate: true, sequenceOrder: 1 }),
      milestone({ id: 'K1', name: 'Key one', isKeyMilestone: true, sequenceOrder: 2 }),
      milestone({ id: 'B1', name: 'Both', isGate: true, isKeyMilestone: true, sequenceOrder: 3 }),
      milestone({ id: 'N1', name: 'Plain', sequenceOrder: 4 }),
    ] });
    const rows = [...host.querySelectorAll('.gantt-row--milestone')];
    expect(rows.map(r => r.querySelector('.gantt-link')?.textContent?.trim())).toEqual(['Gate one', 'Key one', 'Both', 'Plain']);
    expect(rows.map(r => !!r.querySelector('.gantt-gate'))).toEqual([true, false, true, false]);
    expect(rows.map(r => r.querySelector('.gantt-chip--gate')?.textContent?.trim() ?? null)).toEqual(['Gate', null, 'Gate', null]);
    expect(rows.map(r => r.querySelector('.gantt-chip--key')?.textContent?.trim() ?? null)).toEqual([null, 'Key', 'Key', null]);
    expect(rows.map(r => r.querySelector('.gantt-bar--milestone')!.classList.contains('is-key'))).toEqual([false, true, true, false]);

    // On the planned due day (14 June), not the start; it never catches the pointer.
    const gate = rows[0].querySelector('.gantt-gate') as HTMLElement;
    expect(gate.style.left).toBe(fixture.componentInstance.styleOf('2030-06-14', '2030-06-14')['left']);
    expect(gate.style.left).not.toBe(fixture.componentInstance.styleOf('2030-06-03', '2030-06-03')['left']);
    expect(gate.getAttribute('aria-hidden')).toBe('true');

    const labels = rows.map(r => r.querySelector('.gantt-bar--milestone')!.getAttribute('aria-label') ?? '');
    expect(labels[0]).toMatch(/; gate[.;]/);
    expect(labels[1]).toMatch(/; key milestone[.;]/);
    expect(labels[2]).toMatch(/; gate · key milestone[.;]/);
    expect(labels[3]).not.toMatch(/gate|key milestone/);
    expect(text('.gantt-legend')).toContain('Gate (on its planned due day)');
    expect(text('.gantt-legend')).toContain('Key milestone');
  });

  it('F-1: the tooltip says what a milestone is marked as', async () => {
    const c = (await render({ milestones: [] }), fixture.componentInstance);
    expect(c.milestoneTooltipExtra(milestone({ isGate: true, isKeyMilestone: true })).marks).toBe('Gate · Key milestone');
    expect(c.milestoneTooltipExtra(milestone({})).marks).toBeUndefined();
    expect(milestoneMarks({ isGate: false, isKeyMilestone: true })).toBe('Key milestone');
    expect(milestoneMarks({ isGate: false, isKeyMilestone: false })).toBeNull();
  });

  it('PC-1: the project bar’s tooltip shows Completion from the project and Actions done from the stats', async () => {
    const f = pc1();
    await render({ project: f.projectActive });
    fixture.componentRef.setInput('completionRate', f.stats.completionRate);
    fixture.detectChanges();

    host.querySelector('.gantt-bar--project')!.dispatchEvent(new MouseEvent('mouseenter', { clientX: 10, clientY: 10 }));
    fixture.detectChanges();
    const rows = [...host.querySelectorAll('.gantt-tooltip__row')].map(r => [
      (r.querySelector('.gantt-tooltip__label')?.textContent ?? '').trim(),
      (r.querySelector('.gantt-tooltip__value')?.textContent ?? '').replace(/\s+/g, ' ').trim(),
    ]);
    expect(rows).toContain(['Completion', '25%']);
    expect(rows).toContain(['Actions done', '37.5%']);
    expect(rows.map(r => r[0])).not.toContain('Progress');   // the project bar has no Progress row any more
  });


  // ── WO-2026-12 F-4: Freeze planning periods and dependency arrows ──────────
  describe('planning periods and dependency arrows (WO-2026-12 F-4)', () => {
    const periods: ProjectPlanningPeriod[] = [
      { id: 'F1', name: 'Mid-year <freeze>', startDate: '2030-06-10', endDate: '2030-06-12', kind: 'freeze' },
      { id: 'I1', name: 'Registration week', startDate: '2030-06-17', endDate: '2030-06-21', kind: 'information' },
      { id: 'F2', name: 'Far away', startDate: '2033-01-01', endDate: '2033-01-05', kind: 'freeze' },
    ];
    const end = (milestoneId: string | null, date: string) => ({
      projectId: 'P1', projectCode: 'PRJ-2030-001', projectName: 'Campus network', projectStatus: 'active',
      ...(milestoneId ? { milestoneId, milestoneCode: 'MS-' + milestoneId, milestoneName: milestoneId } : {}), date,
    });
    const link = (id: string, pred: string, succ: string, conflict = false) => ({
      id, predecessor: end(pred, '2030-06-14T00:00:00.000Z'), successor: end(succ, '2030-06-17T00:00:00.000Z'),
      slackWorkingDays: conflict ? -1 : 0, isConflict: conflict, createdByUserId: 'u', createdByName: 'U', createdAt: '2030-01-01T00:00:00.000Z', canDelete: true,
    } as unknown as ProjectDependency);
    const list = (inside: ProjectDependency[], projectId = 'P1') =>
      ({ projectId, needs: [], neededBy: [], inside, canAdd: true } as ProjectDependencyList);
    const twoMilestones = [
      milestone({}),
      milestone({ id: 'M2', milestoneCode: 'MS-2', name: 'Build', sequenceOrder: 2, plannedStartDate: '2030-06-17T00:00:00', plannedDueDate: '2030-06-28T00:00:00' }),
    ];

    async function settle(): Promise<void> {
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
      await new Promise(r => requestAnimationFrame(() => r(null)));
      fixture.detectChanges();
    }

    it('asks for the periods through the project, for the calendar\u2019s window', async () => {
      await render({ milestones: [milestone({})], periods });
      expect(periodSvc.forProject).toHaveBeenCalledOnceWith('P1', calendarSvc.getViaProject.calls.mostRecent().args[1] as any);
    });

    it('shades and names the Freeze periods in view only; Information periods are not drawn', async () => {
      await render({ milestones: [milestone({})], periods });
      await settle();
      expect(host.querySelectorAll('.gantt-freeze').length).toBe(1);
      expect(host.querySelectorAll('.gantt-freeze-flag').length).toBe(1);
      expect(text('.gantt-freeze-flag')).toBe('Mid-year <freeze>');
      expect(host.querySelector('.gantt-freeze-flag freeze')).toBeNull();   // text only
      expect(host.querySelector('.gantt-row--freeze')?.getAttribute('aria-hidden')).toBe('true');
      expect(text('.gantt-periods')).toBe('Freeze period: Mid-year <freeze> (Mon 10 Jun 2030 – Wed 12 Jun 2030)');
      expect(text('.gantt-legend')).toContain('Freeze period');
    });

    it('without Freeze periods the chart is as before: no row, no band, no legend entry', async () => {
      await render({ milestones: [milestone({})], periods: [periods[1]] });
      await settle();
      expect(host.querySelector('.gantt-row--freeze')).toBeNull();
      expect(host.querySelector('.gantt-freeze')).toBeNull();
      expect(host.querySelector('.gantt-periods')).toBeNull();
      expect(text('.gantt-legend')).not.toContain('Freeze');
    });

    it('needs Projects.View for the periods (the route\u2019s policy)', async () => {
      await render({ milestones: [milestone({})], periods, denied: ['Projects.View'] });
      expect(periodSvc.forProject).not.toHaveBeenCalled();
    });

    it('says when the periods could not be loaded, with the server\u2019s reason', async () => {
      const err = new HttpErrorResponse({ status: 503, error: { success: false, message: 'Planning periods are not available yet.' } });
      await render({ milestones: [milestone({})], periods: err });
      await settle();
      expect(text('.pg-notice--error')).toBe('Planning periods are not available yet.');
    });

    it('draws an arrow for each link between two of its milestones, hidden from screen readers', async () => {
      await render({ milestones: twoMilestones, dependencies: list([link('D1', 'M1', 'M2')]) });
      await settle();
      const svg = host.querySelector('svg.gantt-arrows');
      expect(svg?.getAttribute('aria-hidden')).toBe('true');
      const arrows = host.querySelectorAll('.gantt-arrow');
      expect(arrows.length).toBe(1);
      expect(arrows[0].classList).not.toContain('gantt-arrow--conflict');
      const lines = Array.from(arrows[0].querySelectorAll('line'));
      expect(lines.length).toBe(3);
      // From below M1's bar to M2's bar: the rows are measured, so y grows.
      expect(Number(lines[1].getAttribute('y2'))).toBeGreaterThan(Number(lines[1].getAttribute('y1')));
      expect(text('.gantt-legend')).toContain('Dependency between milestones');
    });

    it('a conflict is drawn apart and loops back', async () => {
      await render({ milestones: twoMilestones.map(m => m.id === 'M2' ? { ...m, plannedStartDate: '2030-06-14T00:00:00' } : m),
                     dependencies: list([link('D1', 'M1', 'M2', true)]) });
      await settle();
      const arrow = host.querySelector('.gantt-arrow')!;
      expect(arrow.classList).toContain('gantt-arrow--conflict');
      expect(arrow.querySelectorAll('line').length).toBe(5);
    });

    it('no arrows from another project\u2019s list, a missing milestone, or links outside the project', async () => {
      await render({ milestones: twoMilestones, dependencies: list([link('D1', 'M1', 'M2')], 'OTHER') });
      await settle();
      expect(host.querySelector('svg.gantt-arrows')).toBeNull();
      latestDependencies.set(list([link('D2', 'M1', 'GONE')]));
      await settle();
      expect(host.querySelector('svg.gantt-arrows')).toBeNull();
      expect(text('.gantt-legend')).not.toContain('Dependency');
      latestDependencies.set(list([link('D3', 'M1', 'M2')]));
      await settle();
      expect(host.querySelectorAll('.gantt-arrow').length).toBe(1);
    });
  });
});
