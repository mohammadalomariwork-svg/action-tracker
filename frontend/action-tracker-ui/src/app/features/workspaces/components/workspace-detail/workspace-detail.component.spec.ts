import { TestBed } from '@angular/core/testing';

import { ActionItem } from '../../../../core/models/action-item.model';
import { API_ACTION_ITEMS } from '../../../../shared/testing/api-fixtures';
import { provideApi } from '../../../../shared/testing/api-responder';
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

    it('shows the planned end of an item flagged Overdue as late', () => {
      const c = create();
      expect(ITEMS[4].isOverdue).toBeFalse();
      expect(ITEMS.map(i => c.dueDateClass(i) === 'text-danger fw-semibold')).toEqual([false, false, false, false, true, false, false]);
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
