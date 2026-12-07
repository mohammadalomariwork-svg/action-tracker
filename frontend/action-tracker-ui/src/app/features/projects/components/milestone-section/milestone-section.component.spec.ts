import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';

import { MilestoneSectionComponent } from './milestone-section.component';
import { MilestoneService } from '../../services/milestone.service';
import { ProjectService } from '../../services/project.service';
import { ToastService } from '../../../../core/services/toast.service';
import { ActionItemService } from '../../../../core/services/action-item.service';
import { ProjectPeopleService } from '../../../../services/project-people.service';
import { WorkspaceCalendarService } from '../../../../services/workspace-calendar.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ActionStatus } from '../../../../core/models/action-item.model';
import { API_ACTION_ITEMS, API_MILESTONES } from '../../../../shared/testing/api-fixtures';
import { provideApi } from '../../../../shared/testing/api-responder';
import { MilestoneResponse, MilestoneStatusName } from '../../models/milestone.models';

function milestone(over: Partial<MilestoneResponse> = {}): MilestoneResponse {
  return {
    id: 'M1', milestoneCode: 'MS-2030-001', name: 'Design', projectId: 'P1', sequenceOrder: 1,
    plannedStartDate: '2030-06-03T00:00:00Z', plannedDueDate: '2030-06-14T00:00:00Z', isDeadlineFixed: false,
    phaseLabel: 'No phase', isGate: false, isKeyMilestone: false, status: 'notStarted', completionPercentage: 0,
    createdAt: '2030-01-01T00:00:00Z', statusLabel: 'Not Started', canDelete: true,
    ...over,
  };
}

// WO-2026-11 P-4: the milestone section follows the server's flags and keeps "No phase".
describe('MilestoneSectionComponent (WO-2026-11 P-4)', () => {
  let fixture: ComponentFixture<MilestoneSectionComponent>;
  let comp: MilestoneSectionComponent;
  let milestones: jasmine.SpyObj<MilestoneService>;
  let items: jasmine.SpyObj<ActionItemService>;
  let host: HTMLElement;

  async function render(list: MilestoneResponse[], inputs: Record<string, unknown>): Promise<void> {
    milestones = jasmine.createSpyObj<MilestoneService>('MilestoneService', ['getByProject', 'create', 'update', 'delete']);
    milestones.getByProject.and.returnValue(of({ success: true, data: list } as any));
    milestones.update.and.callFake((_p: string, id: string) => of({ success: true, data: { ...list.find(m => m.id === id)! } } as any));
    items = jasmine.createSpyObj<ActionItemService>('ActionItemService', ['getAll', 'create']);
    items.getAll.and.returnValue(of({ success: true, data: { items: [], totalCount: 0 } } as any));
    items.create.and.returnValue(of({ success: true, data: { id: 'A1', milestoneId: 'G1' } } as any));
    const people = jasmine.createSpyObj<ProjectPeopleService>('ProjectPeopleService', ['assignableUsers']);
    people.assignableUsers.and.returnValue(of({ success: true, data: [{ userId: 'u1', userName: 'Una' }] } as any));
    const calendar = jasmine.createSpyObj<WorkspaceCalendarService>('WorkspaceCalendarService', ['get', 'getViaProject']);
    calendar.get.and.returnValue(of(null as any));
    calendar.getViaProject.and.returnValue(of(null as any));

    await TestBed.configureTestingModule({
      imports: [MilestoneSectionComponent],
      providers: [
        provideRouter([]),
        { provide: MilestoneService, useValue: milestones },
        { provide: ProjectService, useValue: jasmine.createSpyObj('ProjectService', ['getById']) },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['success', 'error', 'warning', 'info']) },
        { provide: ActionItemService, useValue: items },
        { provide: ProjectPeopleService, useValue: people },
        { provide: WorkspaceCalendarService, useValue: calendar },
        {
          provide: PermissionStateService,
          useValue: { permissions$: new BehaviorSubject<unknown[]>([]), hasPermission: () => true },
        },
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(MilestoneSectionComponent);
    comp = fixture.componentInstance;
    fixture.componentRef.setInput('projectId', 'P1');
    fixture.componentRef.setInput('workspaceId', 'W1');
    for (const [k, v] of Object.entries(inputs)) fixture.componentRef.setInput(k, v);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  const buttons = (text: string) =>
    [...host.querySelectorAll('button')].filter(b => b.textContent?.includes(text)) as HTMLButtonElement[];

  it('offers Add / Edit and Delete only where the flags allow it', async () => {
    await render([milestone(), milestone({ id: 'M2', name: 'Build', canDelete: false })],
      { canManage: true, canManageItems: true });
    expect(buttons('Add Milestone').length).toBe(1);
    const addItem = buttons('Add Action Item')[0];
    expect(addItem.disabled).toBeFalse();
    expect(buttons('Edit').length).toBeGreaterThan(0);
    // Delete only on the milestone the server says can go (the other holds items).
    expect(host.querySelectorAll('.ms-table-wrapper .ms-action-btn--danger').length).toBe(1);
  });

  it('shows the server\'s reason instead of the controls on a closed project', async () => {
    await render([milestone({ canDelete: false })], {
      canManage: true, canManageItems: false, itemsLockedReason: 'This project is completed: …',
    });
    expect(buttons('Add Milestone').length).toBe(0);
    expect(buttons('Add Action Item').length).toBe(0);
    expect(host.querySelectorAll('.ms-table-wrapper .ms-action-btn--danger').length).toBe(0);
    expect(host.querySelector('.ms-locked-note')?.textContent).toContain('This project is completed');
  });

  it('keeps a milestone without a phase without one when it is saved', async () => {
    await render([milestone({ phase: undefined })], { canManage: true, canManageItems: true });
    expect(host.querySelector('.ms-table-wrapper .ms-no-phase')?.textContent).toContain('No phase');

    comp.openEditForm(comp.milestones()[0]);
    fixture.detectChanges();
    const select = host.querySelector('#ms-form-phase') as HTMLSelectElement;
    expect(select.options[0].textContent?.trim()).toBe('No phase');
    expect(comp.milestoneForm()!.formPhase()).toBeNull();

    comp.submitForm();
    expect(milestones.update).toHaveBeenCalled();
    expect(milestones.update.calls.mostRecent().args[2].phase).toBeNull();
  });

  it('disables the planned dates of a frozen milestone when editing', async () => {
    await render([milestone({ phase: 'planning' })], { canManage: true, canManageItems: true, plannedDatesFrozen: true });
    comp.openEditForm(comp.milestones()[0]);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect((host.querySelector('#ms-form-start') as HTMLInputElement).disabled).toBeTrue();
    // WO-2026-11 P-4b: the hint says who may change them (the flag is per caller now).
    expect(host.querySelector('#ms-form-dates-frozen')?.textContent).toContain("Only the project's managers");
    expect(comp.milestoneForm()!.formPhase()).toBe(2);
  });

  it('P-4b: after the baseline a manager changes the dates with an optional reason, and the list shows the variance', async () => {
    await render([
      milestone({ baselinePlannedDueDate: '2030-06-14T00:00:00Z', plannedEndBaselineVarianceDays: 3 }),
      milestone({ id: 'M2', name: 'Added', addedAfterBaseline: true }),
    ], { canManage: true, canManageItems: true, plannedDatesFrozen: false, projectHasBaseline: true });
    const cells = Array.from(host.querySelectorAll('tbody tr')).map(r => r.textContent ?? '');
    expect(cells.some(t => t.includes('3 days late'))).toBeTrue();
    expect(cells.some(t => t.includes('Added after approval'))).toBeTrue();

    comp.openEditForm(comp.milestones()[0]);
    fixture.detectChanges();
    expect(host.querySelector('#ms-form-schedule-reason')).toBeNull('no reason until a date changes');
    comp.milestoneForm()!.formPlannedDueDate.set('2030-06-19');
    fixture.detectChanges();
    expect(host.querySelector('#ms-form-schedule-reason')).not.toBeNull();
    comp.milestoneForm()!.scheduleReason = '  Testing takes longer ';
    comp.submitForm();
    expect(milestones.update.calls.mostRecent().args[2].scheduleChangeReason).toBe('Testing takes longer');
  });

  it('adds an action item without a milestone (the General one)', async () => {
    await render([], { canManage: true, canManageItems: true });
    comp.openActionForm();
    comp.aiTitle.set('Loose end');
    comp.aiDueDate.set('2030-06-14');
    comp.aiAssigneeIds.set(['u1']);
    comp.submitActionForm();
    expect(items.create).toHaveBeenCalled();
    expect(items.create.calls.mostRecent().args[0].milestoneId).toBeUndefined();
    expect(milestones.getByProject).toHaveBeenCalledTimes(2);   // reloaded: the General milestone may be new
  });

  // ── WO-2026-12 F-1 ──────────────────────────────────────────────────────────

  it('F-1: marks gates and key milestones in the list, and nothing on the others', async () => {
    await render([
      milestone({ id: 'A', name: 'Gate A', isGate: true, sequenceOrder: 1 }),
      milestone({ id: 'B', name: 'Plain B', sequenceOrder: 2 }),
      milestone({ id: 'C', name: 'Key C', isKeyMilestone: true, sequenceOrder: 3 }),
    ], { canManage: true });
    const marks = [...host.querySelectorAll('table app-milestone-marks')]
      .map(e => (e.textContent ?? '').replace(/\s+/g, ' ').trim());
    expect(marks).toEqual(['Gate', '', 'Key milestone']);
  });
});

describe('MilestoneSectionComponent — reads the statuses the API sends', () => {
  it('has a colour of its own for each milestone and action-item status', () => {
    TestBed.configureTestingModule({ providers: provideApi({}).providers });
    const c = TestBed.createComponent(MilestoneSectionComponent).componentInstance;
    expect(API_MILESTONES.map(m => c.statusBadgeClass(m['status'] as MilestoneStatusName))).toEqual([
      'ms-status-badge--not-started', 'ms-status-badge--in-progress', 'ms-status-badge--completed', 'ms-status-badge--delayed', 'ms-status-badge--cancelled']);
    expect(API_ACTION_ITEMS.slice(1, 5).map(i => c.actionStatusClass(i['statusCode'] as ActionStatus).split('--')[1]))
      .toEqual(['inprogress', 'inreview', 'done', 'overdue']);
  });
});
