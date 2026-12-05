import { TestBed } from '@angular/core/testing';

import { API_MANAGEMENT_DASHBOARD } from '../../shared/testing/api-fixtures';
import { provideApi, texts } from '../../shared/testing/api-responder';
import { ReportsComponent } from './reports.component';

describe('ReportsComponent', () => {
  it('names the statuses of the distribution', () => {
    TestBed.configureTestingModule({ providers: provideApi({
      '/dashboard/kpis': API_MANAGEMENT_DASHBOARD['kpis'], '/dashboard/status-breakdown': API_MANAGEMENT_DASHBOARD['statusBreakdown'], '/team-members': [],
    }).providers });
    const f = TestBed.createComponent(ReportsComponent);
    f.detectChanges();
    f.detectChanges();
    expect(texts(f.nativeElement, '.breakdown-label')).toEqual(['To Do', 'In Progress', 'In Review', 'Done', 'Overdue', 'Deferred', 'Cancelled']);
    f.destroy();
  });
});
