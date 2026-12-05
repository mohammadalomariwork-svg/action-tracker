import { TestBed } from '@angular/core/testing';

import { API_PLAN_APPROVAL_REQUESTS } from '../../../shared/testing/api-fixtures';
import { provideApi } from '../../../shared/testing/api-responder';
import { StrategyPageComponent } from './strategy-page.component';

describe('StrategyPageComponent', () => {
  it('finds the pending approval request among the requests the API sends', () => {
    TestBed.configureTestingModule({ providers: provideApi({}).providers });
    const c = TestBed.createComponent(StrategyPageComponent).componentInstance;
    c.approvalHistory.set(API_PLAN_APPROVAL_REQUESTS as never);
    expect(c.currentPendingRequest()?.id).toBe(API_PLAN_APPROVAL_REQUESTS[0]['id'] as string);
    c.approvalHistory.set(API_PLAN_APPROVAL_REQUESTS.slice(1) as never);
    expect(c.currentPendingRequest()).toBeNull();
  });
});
