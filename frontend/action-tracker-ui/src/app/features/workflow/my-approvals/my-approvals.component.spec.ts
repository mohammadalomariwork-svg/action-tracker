import { TestBed } from '@angular/core/testing';

import { API_KPI_ACTUAL_GRID, API_PLAN_APPROVAL_REQUESTS, API_STATUS_CHANGE_REQUEST } from '../../../shared/testing/api-fixtures';
import { apiPage, provideApi, texts } from '../../../shared/testing/api-responder';
import { MyApprovalsComponent } from './my-approvals.component';
// Generated from the DTOs with the API's JSON options (apishape F3Fixtures) — not written by hand.
import F3 from '../../projects/components/project-decisions/testing/api-fixtures-f3.json';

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

  // WO-2026-12 F-3: my pending decisions as decision owner.
  describe('Decisions tab (WO-2026-12 F-3)', () => {
    function openWith(granted?: readonly string[]) {
      const api = provideApi({ '/decisions/mine': F3.mine, '/pending-reviews': apiPage([]) }, {}, granted);
      TestBed.configureTestingModule({ providers: api.providers });
      const f = TestBed.createComponent(MyApprovalsComponent);
      f.detectChanges();
      return { f, requests: api.requests };
    }

    it("is offered only with Projects.View (the route's policy)", () => {
      const { f } = openWith(['Workflow.View']);
      expect(f.nativeElement.querySelector('#ma-tab-decisions')).toBeNull();
      f.destroy();
    });

    it("loads my decisions when opened: a link to the project's Decisions view, Decide where allowed", () => {
      const { f, requests } = openWith();
      expect(requests.some(r => r.url.endsWith('/decisions/mine'))).toBeFalse();
      (f.nativeElement.querySelector('#ma-tab-decisions') as HTMLButtonElement).click();
      f.detectChanges();

      expect(requests.filter(r => r.url.endsWith('/decisions/mine')).length).toBe(1);
      const host = f.nativeElement as HTMLElement;
      expect(texts(host, '#ma-tab-decisions .badge')).toEqual(['2']);
      expect(texts(host, '.ma-decision .request-code')).toEqual(['DEC-001', 'DEC-001']);
      const links = [...host.querySelectorAll<HTMLAnchorElement>('.ma-decision .request-code')].map(a => a.getAttribute('href'));
      expect(links).toEqual([
        `/projects/${F3.mine[0].projectId}?view=decisions`,
        `/projects/${F3.mine[1].projectId}?view=decisions`,
      ]);
      expect(texts(host, '.ma-decision .request-card__title')[1]).toBe('DEC-001 Sign the data-sharing agreement · PRJ-2026-060 Research data platform');
      expect(texts(host, '.ma-decision .badge')).toEqual(['Overdue', 'Waiting 12 days']);
      expect(texts(host, '.ma-decision .request-card__actions button')).toEqual(['Decide DEC-001', 'Decide DEC-001']);
      f.destroy();
    });

    it('offers Decide only where the server says canDecide', () => {
      const mine = JSON.parse(JSON.stringify(F3.mine)) as typeof F3.mine;
      mine[0].canDecide = false;
      const api = provideApi({ '/decisions/mine': mine, '/pending-reviews': apiPage([]) });
      TestBed.configureTestingModule({ providers: api.providers });
      const f = TestBed.createComponent(MyApprovalsComponent);
      f.detectChanges();
      f.componentInstance.switchTab('decisions');
      f.detectChanges();
      const cards = [...(f.nativeElement as HTMLElement).querySelectorAll('.ma-decision')];
      expect(cards.map(c => texts(c as HTMLElement, '.request-card__actions button'))).toEqual([[], ['Decide DEC-001']]);
      f.destroy();
    });

    it('says when nothing waits', () => {
      const api = provideApi({ '/decisions/mine': [], '/pending-reviews': apiPage([]) });
      TestBed.configureTestingModule({ providers: api.providers });
      const f = TestBed.createComponent(MyApprovalsComponent);
      f.detectChanges();
      f.componentInstance.switchTab('decisions');
      f.detectChanges();
      expect(texts(f.nativeElement, '.empty-state h4')).toEqual(['No decisions waiting for you']);
      expect(f.nativeElement.querySelector('#ma-tab-decisions .badge')).toBeNull();
      f.destroy();
    });
  });
});
