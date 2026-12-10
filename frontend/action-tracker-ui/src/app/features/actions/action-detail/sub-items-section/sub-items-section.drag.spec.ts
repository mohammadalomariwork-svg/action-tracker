import { HttpRequest } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';

import { ActionItem } from '../../../../core/models/action-item.model';
import { AuthService } from '../../../../core/services/auth.service';
import { API_ACTION_ITEMS } from '../../../../shared/testing/api-fixtures';
import { provideApi } from '../../../../shared/testing/api-responder';
import { db3 } from '../../../../shared/testing/db3-fixtures';
import { SubItemsSectionComponent } from './sub-items-section.component';

/**
 * WO-2026-15 DB-3 (Q9): sub-items are dragged by a handle beside their arrows — the same save (PUT …/sub-items/reorder
 * with the whole order) — where the arrows are offered: the parent takes changes, the caller works on the item and holds
 * ActionItems.Edit. Responses: `api-fixtures-db3.json` and `api-fixtures.ts`, generated from the DTOs.
 */
describe('SubItemsSectionComponent — dragging (WO-2026-15 DB-3)', () => {
  const parent = API_ACTION_ITEMS[0] as unknown as ActionItem;

  function render(list: unknown, granted?: string[], item: ActionItem = parent) {
    const fx = db3();
    const api = provideApi({ '/sub-items': list, '/sub-items/reorder': fx.subItemsReordered }, {}, granted);
    TestBed.configureTestingModule({
      imports: [SubItemsSectionComponent],
      providers: [...api.providers, { provide: AuthService, useValue: { currentUser$: of({ userId: 'u-admin' }) } }],
    });
    const fixture = TestBed.createComponent(SubItemsSectionComponent);
    fixture.componentRef.setInput('actionItem', item);
    fixture.detectChanges();
    fixture.detectChanges();
    return { fixture, host: fixture.nativeElement as HTMLElement, requests: api.requests, fx };
  }
  const titles = (host: HTMLElement) => [...host.querySelectorAll('.si-row__title')].map(t => t.textContent!.trim());
  const puts = (requests: HttpRequest<unknown>[]) => requests.filter(r => r.method === 'PUT' && r.url.endsWith('/sub-items/reorder'));

  it('saves a dragged sub-item with the whole new order, as the arrows do', () => {
    const { fixture, host, requests, fx } = render(db3().subItemsOpen);
    expect(titles(host)).toEqual(['Collect the figures', 'Draft the note', 'Send for review']);
    expect(host.querySelectorAll('.si-row .si-grip').length).toBe(3);
    expect(host.querySelector('.si-list.cdk-drop-list-disabled')).toBeNull();

    fixture.componentInstance.dropped({ previousIndex: 2, currentIndex: 0 } as never);
    fixture.detectChanges();
    expect(puts(requests).length).toBe(1);
    expect(puts(requests)[0].body).toEqual(fx.subItemsReorderBody);
    expect(titles(host)).toEqual(['Send for review', 'Collect the figures', 'Draft the note']);

    fixture.componentInstance.dropped({ previousIndex: 1, currentIndex: 1 } as never);
    expect(puts(requests).length).withContext('dropped where it was').toBe(1);
  });

  it('offers no handle and no drag while the parent takes no changes, without ActionItems.Edit, or without the right to work on it', () => {
    let r = render(db3().subItemsLocked);
    expect(r.host.querySelector('.si-grip')).toBeNull();
    expect(r.host.querySelector('.si-list.cdk-drop-list-disabled')).not.toBeNull();

    TestBed.resetTestingModule();
    r = render(db3().subItemsOpen, ['ActionItems.View']);
    expect(r.host.querySelector('.si-grip')).toBeNull();
    expect(r.host.querySelector('.si-list.cdk-drop-list-disabled')).not.toBeNull();

    TestBed.resetTestingModule();
    r = render(db3().subItemsOpen, undefined, { ...parent, canWork: false });
    expect(r.host.querySelector('.si-grip')).toBeNull();
    expect(r.host.querySelector('.si-list.cdk-drop-list-disabled')).not.toBeNull();
  });
});
