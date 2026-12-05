import { TestBed } from '@angular/core/testing';

import { API_MILESTONES } from '../../../../shared/testing/api-fixtures';
import { provideApi } from '../../../../shared/testing/api-responder';
import { MilestoneStatusName } from '../../models/milestone.models';
import { MilestoneDetailComponent } from './milestone-detail.component';

// Its action-item list and form: workspace-detail.component.spec.ts.
describe('MilestoneDetailComponent', () => {
  it('has a colour of its own for each milestone status the API sends', () => {
    TestBed.configureTestingModule({ providers: provideApi({}).providers });
    const c = TestBed.createComponent(MilestoneDetailComponent).componentInstance;
    expect(API_MILESTONES.map(m => c.milestoneStatusClass(m['status'] as MilestoneStatusName))).toEqual([
      'badge bg-secondary', 'badge bg-primary', 'badge bg-success', 'badge bg-warning text-dark', 'badge bg-danger']);
  });
});
