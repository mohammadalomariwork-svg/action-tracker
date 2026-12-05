import { TestBed } from '@angular/core/testing';

import { API_KPI_ACTUAL_GRID, API_PLAN_APPROVAL_REQUESTS, API_STATUS_CHANGE_REQUEST } from '../../../shared/testing/api-fixtures';
import { apiPage, provideApi, texts } from '../../../shared/testing/api-responder';
import { MyApprovalsComponent } from './my-approvals.component';

const ACTUALS = (API_KPI_ACTUAL_GRID['rows'] as { current?: unknown }[]).map(r => r.current).filter(Boolean);

describe('MyApprovalsComponent — names the statuses the API sends', () => {
  function open(routes: Record<string, unknown>) {
    TestBed.configureTestingModule({ providers: provideApi(routes).providers });
    const f = TestBed.createComponent(MyApprovalsComponent);
    f.detectChanges();
    return f;
  }

  it('a status-change request', () => {
    const f = open({ '/pending-reviews': apiPage([API_STATUS_CHANGE_REQUEST]) });
    f.detectChanges();
    expect(texts(f.nativeElement, '.request-details .detail-value')).toEqual(['In Progress', 'Deferred']);
    f.destroy();
  });

  it('strategic-plan requests', () => {
    const f = open({ '/my-requests': API_PLAN_APPROVAL_REQUESTS, '/pending-reviews': apiPage([]) });
    f.componentInstance.activeTab.set('strategy');
    f.componentInstance.strategyPendingReviews.set(API_PLAN_APPROVAL_REQUESTS as never);
    f.detectChanges();
    expect(texts(f.nativeElement, '.badge')).toEqual(['Initial', 'Pending', 'Revision', 'Approved', 'Initial', 'Rejected']);
    f.destroy();
  });

  it('KPI actuals', () => {
    const f = open({ '/pending-reviews': apiPage([]) });
    f.componentInstance.activeTab.set('kpiActuals');
    f.componentInstance.kpiActualPendingReviews.set(ACTUALS as never);
    f.detectChanges();
    expect(texts(f.nativeElement, '.badge').filter(t => !t.startsWith('Q'))).toEqual(['Approved', 'Pending Approval', 'Draft']);
    f.destroy();
  });
});
