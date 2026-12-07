import { ComponentFixture, TestBed } from '@angular/core/testing';

import { MilestoneFormComponent } from './milestone-form.component';
import { GENERAL_MILESTONE_FLAGS_MESSAGE, MilestoneResponse } from '../../models/milestone.models';
import { toWorkspaceCalendarRules } from '../../../../services/workspace-calendar.service';

const day = (dow: string, working: boolean) => ({ dayOfWeek: dow, isWorkingDay: working, startTime: working ? '08:00:00' : null, endTime: working ? '17:00:00' : null });
const calendar = toWorkspaceCalendarRules({
  workspaceId: 'W1', workCalendarId: null, calendarId: 'K1', calendarName: 'KU Standard', timeZoneId: 'Asia/Dubai', isDefault: true,
  isInherited: true, from: '2030-01-01', to: '2031-12-31',
  exceptions: [{ id: 'H', name: 'Holiday', startDate: '2030-06-12', endDate: '2030-06-12', isWorkingDay: false, startTime: null, endTime: null }],
  days: [day('sunday', false), day('monday', true), day('tuesday', true), day('wednesday', true), day('thursday', true), day('friday', true), day('saturday', false)],
} as any);

const milestone: MilestoneResponse = {
  id: 'M1', milestoneCode: 'MS-1', name: 'Design', projectId: 'P1', sequenceOrder: 1,
  plannedStartDate: '2030-06-10T00:00:00', plannedDueDate: '2030-06-21T00:00:00', isDeadlineFixed: false,
  phaseLabel: 'No phase', isGate: false, isKeyMilestone: false, status: 'notStarted', completionPercentage: 0, createdAt: '2030-01-01T00:00:00', statusLabel: 'Not Started',
};

/** WO-2026-11 P-3: the milestone form (extracted from the List view) and item 7 — moving the milestone's items with it. */
describe('MilestoneFormComponent (WO-2026-11 P-3)', () => {
  let fixture: ComponentFixture<MilestoneFormComponent>;
  let host: HTMLElement;

  async function render(inputs: Record<string, unknown>): Promise<MilestoneFormComponent> {
    await TestBed.configureTestingModule({ imports: [MilestoneFormComponent] }).compileComponents();
    fixture = TestBed.createComponent(MilestoneFormComponent);
    for (const [k, v] of Object.entries({ calendar, ...inputs })) fixture.componentRef.setInput(k, v);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    host = fixture.nativeElement;
    return fixture.componentInstance;
  }

  it('offers moving the items, ticked, when a dragged bar moved both dates by the same working days, and sends it', async () => {
    // 10 → 13 June is 2 working days (the 12th is a holiday); 21 → 25 June is 2 too.
    const form = await render({ milestone, initial: { plannedStartDate: '2030-06-13', plannedDueDate: '2030-06-25' }, movableItemCount: 2, moveItemsInitially: true });
    expect(form.moveShift()).toBe(2);
    const box = host.querySelector('#ms-form-move-items') as HTMLInputElement;
    expect(box?.checked).toBeTrue();
    expect(host.querySelector('label[for="ms-form-move-items"]')?.textContent).toContain('Move its 2 action items');
    expect(form.updatePayload().moveActionItems).toBeTrue();
  });

  it('leaves the items alone when unticked, on a resize, or without items that could move', async () => {
    const form = await render({ milestone, initial: { plannedStartDate: '2030-06-13', plannedDueDate: '2030-06-25' }, movableItemCount: 2, moveItemsInitially: true });
    form.moveItems.set(false);
    expect(form.updatePayload().moveActionItems).toBeUndefined();

    form.formPlannedDueDate.set('2030-06-24');   // start +2, end +1: a resize
    fixture.detectChanges();
    expect(form.moveShift()).toBeNull();
    expect(host.querySelector('#ms-form-move-items')).toBeNull();
    form.moveItems.set(true);
    expect(form.updatePayload().moveActionItems).toBeUndefined();
  });

  it('never offers it in the List view (no items passed) or for a new milestone', async () => {
    const form = await render({ milestone, initial: { plannedStartDate: '2030-06-13', plannedDueDate: '2030-06-25' } });
    expect(form.moveShift()).toBeNull();
    TestBed.resetTestingModule();
    const created = await render({ initial: { name: 'New', sequenceOrder: 2, phase: null, plannedStartDate: '2030-06-10', plannedDueDate: '2030-06-21' }, movableItemCount: 3 });
    expect(created.moveShift()).toBeNull();
    expect(created.createPayload()).toEqual(jasmine.objectContaining({ name: 'New', phase: null, plannedStartDate: '2030-06-10', plannedDueDate: '2030-06-21', sequenceOrder: 2 }));
  });

  it('checks what the server checks, with its wording', async () => {
    const form = await render({ milestone });
    form.formName.set(' ');
    expect(form.problem()).toBe('Name is required.');
    form.formName.set('Design');
    form.formPlannedDueDate.set('2030-06-01');
    expect(form.problem()).toContain('on or after the planned start date');
    form.formPlannedDueDate.set('2030-06-15');   // a Saturday
    expect(form.problem()).toContain('15');
  });

  it('is read-only when the caller cannot change the project\'s milestones', async () => {
    await render({ milestone, readOnly: true });
    expect((host.querySelector('#ms-form-name') as HTMLInputElement).matches(':disabled')).toBeTrue();
    expect((host.querySelector('#ms-form-due') as HTMLInputElement).matches(':disabled')).toBeTrue();
  });

  // ── WO-2026-12 F-1: gate and key-milestone switches ──────────────────────────

  it('F-1: loads the flags, sends them in the update and counts a change as unsaved', async () => {
    const form = await render({ milestone: { ...milestone, isGate: true } });
    expect((host.querySelector('#ms-form-is-gate') as HTMLInputElement).checked).toBeTrue();
    expect((host.querySelector('#ms-form-is-key') as HTMLInputElement).checked).toBeFalse();
    expect(form.isDirty()).toBeFalse();
    (host.querySelector('#ms-form-is-key') as HTMLInputElement).click();
    fixture.detectChanges();
    expect(form.isDirty()).toBeTrue();
    expect(form.updatePayload()).toEqual(jasmine.objectContaining({ isGate: true, isKeyMilestone: true }));
    expect(form.problem()).toBeNull();
  });

  it('F-1: a new milestone sends the switches as set, off by default', async () => {
    const form = await render({ initial: { name: 'Go-live', sequenceOrder: 1, phase: null, plannedStartDate: '2030-06-10', plannedDueDate: '2030-06-21' } });
    expect(form.createPayload()).toEqual(jasmine.objectContaining({ isGate: false, isKeyMilestone: false }));
    (host.querySelector('#ms-form-is-gate') as HTMLInputElement).click();
    fixture.detectChanges();
    expect(form.createPayload()).toEqual(jasmine.objectContaining({ isGate: true, isKeyMilestone: false }));
  });

  it('F-1: the General milestone cannot be flagged — switches disabled, the server\'s reason shown and checked', async () => {
    const form = await render({ milestone: { ...milestone, isGeneral: true } });
    expect((host.querySelector('#ms-form-is-gate') as HTMLInputElement).matches(':disabled')).toBeTrue();
    expect((host.querySelector('#ms-form-is-key') as HTMLInputElement).matches(':disabled')).toBeTrue();
    expect(host.querySelector('#ms-form-flags-general')?.textContent).toContain(GENERAL_MILESTONE_FLAGS_MESSAGE);
    form.formIsKeyMilestone.set(true);
    expect(form.problem()).toBe(GENERAL_MILESTONE_FLAGS_MESSAGE);
  });

  it('F-1: an ordinary milestone has its switches enabled and no General note', async () => {
    await render({ milestone });
    expect((host.querySelector('#ms-form-is-gate') as HTMLInputElement).matches(':disabled')).toBeFalse();
    expect(host.querySelector('#ms-form-flags-general')).toBeNull();
  });

});
