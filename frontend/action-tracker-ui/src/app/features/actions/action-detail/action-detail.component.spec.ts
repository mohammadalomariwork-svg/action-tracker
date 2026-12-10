import { TestBed } from '@angular/core/testing';

import { ActionItem } from '../../../core/models/action-item.model';
import { API_ACTION_ITEMS, API_STATUS_CHANGE_REQUEST } from '../../../shared/testing/api-fixtures';
import { provideApi, texts } from '../../../shared/testing/api-responder';
import { o6 } from '../../../shared/testing/o6-fixtures';
import { ActionDetailComponent } from './action-detail.component';

describe('ActionDetailComponent — reads the statuses and priorities the API sends', () => {
  function open(item: Record<string, unknown>) {
    const id = item['id'] as string;
    const api = provideApi({ [`/action-items/${id}`]: item }, { id });
    TestBed.configureTestingModule({ providers: api.providers });
    const f = TestBed.createComponent(ActionDetailComponent);
    f.detectChanges();
    f.detectChanges();
    return f;
  }

  it('colours the badges for the item\'s status and priority', () => {
    const f = open(API_ACTION_ITEMS[3]);   // Done, Critical
    const host = f.nativeElement as HTMLElement;
    const badge = (label: string) => [...host.querySelectorAll('span.badge')].find(b => b.textContent!.trim() === label)?.className;
    expect(badge('Done')).toBe('badge bg-success');
    expect(badge('Critical')).toBe('badge bg-danger');
    f.destroy();
  });

  it('shows the planned end of an item flagged Overdue as late', () => {
    const f = open(API_ACTION_ITEMS[4]);
    expect(f.componentInstance.dueDateClass(f.componentInstance.item()!)).toBe('text-danger fw-semibold');
    f.destroy();
  });

  it('keeps a Cancelled item in its status when it is edited', () => {
    const f = open(API_ACTION_ITEMS[6]);
    f.componentInstance.openEditForm();
    expect(f.componentInstance.editForm.status as number).toBe((API_ACTION_ITEMS[6] as unknown as ActionItem).statusCode);
    expect(f.componentInstance.editStatusOptions.at(-1)!.label).toBe('Cancelled');
    f.destroy();
  });

  it('O-6: shows the e-mail the item was created from in its header card, asked for with its type and id', () => {
    const item = API_ACTION_ITEMS[1];
    const id = item['id'] as string;
    const api = provideApi({ [`/action-items/${id}`]: item, '/email-links': o6().emailLinksItem.data }, { id });
    TestBed.configureTestingModule({ providers: api.providers });
    const f = TestBed.createComponent(ActionDetailComponent);
    f.detectChanges();
    f.detectChanges();
    const host = f.nativeElement as HTMLElement;
    const asked = api.requests.filter(r => r.url.endsWith('/email-links'));
    expect(asked.length).toBe(1);
    expect(asked[0].params.get('entityType')).toBe('ActionItem');
    expect(asked[0].params.get('entityId')).toBe(id);
    expect(texts(host, '.wd-merged-header app-email-origin .eo__summary')).toEqual(['Created from e-mail — Sara Facilities, Dec 8, 2026']);
    f.destroy();
  });

  it('names the statuses of a status-change request', () => {
    const f = open(API_ACTION_ITEMS[1]);
    f.componentInstance.showWorkflowHistory.set(true);
    f.componentInstance.workflowRequests.set([API_STATUS_CHANGE_REQUEST as never]);
    f.detectChanges();
    expect(texts(f.nativeElement, '.wf-request-entry__detail')).toEqual(['In Progress → Deferred']);
    f.destroy();
  });
});
