import { TestBed } from '@angular/core/testing';

import { provideApi } from '../../../../shared/testing/api-responder';
import { db3 } from '../../../../shared/testing/db3-fixtures';
import { ManageApproversDialogComponent } from './manage-approvers-dialog.component';

/**
 * WO-2026-15 DB-3 (Q9): in the strategic plan's Manage Approvers panel the chain is dragged by a handle beside the
 * arrows — the same change (renumbered levels), sent by Save like the arrows' (PUT /strategic-plans/{id}/approvers).
 * Responses: `api-fixtures-db3.json`, generated from the DTOs.
 */
describe('ManageApproversDialogComponent — dragging (WO-2026-15 DB-3)', () => {
  function render() {
    const fx = db3();
    const api = provideApi({ '/approvers': fx.planApprovers });
    TestBed.configureTestingModule({ imports: [ManageApproversDialogComponent], providers: api.providers });
    const fixture = TestBed.createComponent(ManageApproversDialogComponent);
    fixture.componentInstance.planId = fx.planId;
    fixture.componentInstance.existingApprovers = fx.planApprovers;
    fixture.detectChanges();
    return { fixture, host: fixture.nativeElement as HTMLElement, requests: api.requests, fx };
  }
  const names = (host: HTMLElement) => [...host.querySelectorAll('.ma-chain-name')].map(n => n.textContent!.trim());
  const levels = (host: HTMLElement) => [...host.querySelectorAll('.ma-level-badge')].map(n => n.textContent!.trim());

  it('a dragged approver takes the new level, the others renumbered, and Save sends that chain', () => {
    const { fixture, host, requests, fx } = render();
    expect(host.querySelectorAll('.ma-chain-item .ma-grip').length).toBe(3);

    fixture.componentInstance.dropped({ previousIndex: 2, currentIndex: 0 } as never);
    fixture.detectChanges();
    expect(names(host)).toEqual(['Khalid Third', 'Fatima First', 'Hessa Second']);
    expect(levels(host)).toEqual(['L1', 'L2', 'L3']);
    expect(fixture.componentInstance.chain().map(a => a.order)).toEqual([1, 2, 3]);
    expect(requests.filter(r => r.method === 'PUT').length).withContext('nothing saved before Save').toBe(0);

    fixture.componentInstance.save();
    const put = requests.filter(r => r.method === 'PUT' && r.url.endsWith(`/strategic-plans/${fx.planId}/approvers`));
    expect(put.length).toBe(1);
    expect(put[0].body).toEqual(fx.planApproversSaveBody);
  });

  it('a drop where it was changes nothing, and nothing can be dragged while saving', () => {
    const { fixture, host } = render();
    fixture.componentInstance.dropped({ previousIndex: 1, currentIndex: 1 } as never);
    fixture.detectChanges();
    expect(names(host)).toEqual(['Fatima First', 'Hessa Second', 'Khalid Third']);

    fixture.componentInstance.submitting.set(true);
    fixture.detectChanges();
    expect(host.querySelector('.ma-chain.cdk-drop-list-disabled')).not.toBeNull();
  });
});
