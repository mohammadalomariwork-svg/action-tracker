import { TestBed } from '@angular/core/testing';

import { API_MILESTONES } from '../../../../shared/testing/api-fixtures';
import { provideApi } from '../../../../shared/testing/api-responder';
import { of } from 'rxjs';
import { MilestoneResponse, MilestoneStatusName } from '../../models/milestone.models';
import { MilestoneService } from '../../services/milestone.service';
import { MilestoneDetailComponent } from './milestone-detail.component';

// Its action-item list and form: workspace-detail.component.spec.ts.
describe('MilestoneDetailComponent', () => {
  it('has a colour of its own for each milestone status the API sends', () => {
    TestBed.configureTestingModule({ providers: provideApi({}).providers });
    const c = TestBed.createComponent(MilestoneDetailComponent).componentInstance;
    expect(API_MILESTONES.map(m => c.milestoneStatusClass(m['status'] as MilestoneStatusName))).toEqual([
      'badge bg-secondary', 'badge bg-primary', 'badge bg-success', 'badge bg-warning text-dark', 'badge bg-danger']);
  });

  // WO-2026-12 F-1: the milestone page's own edit drawer (not MilestoneFormComponent) carries the flags.
  it('F-1: the edit drawer loads the gate / key flags and sends them in the update', () => {
    TestBed.configureTestingModule({ providers: provideApi({}).providers });
    const c = TestBed.createComponent(MilestoneDetailComponent).componentInstance;
    const update = spyOn(TestBed.inject(MilestoneService), 'update').and.returnValue(of({ success: true, data: null } as any));
    c.projectId = 'P1';
    c.milestoneId = String(API_MILESTONES[0]['id']);
    c.milestone = { ...(API_MILESTONES[0] as unknown as MilestoneResponse), isGate: true, isKeyMilestone: false };

    c.openEditMilestoneForm();
    expect([c.milestoneEditForm.isGate, c.milestoneEditForm.isKeyMilestone]).toEqual([true, false]);
    c.milestoneEditForm.isKeyMilestone = true;
    c.saveEditMilestone();

    expect(update).toHaveBeenCalledTimes(1);
    expect(update.calls.mostRecent().args[2]).toEqual(jasmine.objectContaining({ isGate: true, isKeyMilestone: true }));
  });
});
