import { TestBed } from '@angular/core/testing';

import { ActionItem } from '../../../core/models/action-item.model';
import { API_ACTION_ITEMS, API_STATUS_CHANGE_REQUEST } from '../../../shared/testing/api-fixtures';
import { provideApi, texts } from '../../../shared/testing/api-responder';
import { o6 } from '../../../shared/testing/o6-fixtures';
import { cm2 } from '../../../shared/testing/cm2-fixtures';
import { mm5 } from '../../../shared/testing/mm5-fixtures';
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

  it('CM-2: an item made from a committee action names its committee in the header card, under the e-mail line', () => {
    const item = cm2().converted.data.actionItem as unknown as Record<string, unknown>;
    const id = item['id'] as string;
    // MM-5: a Meeting item asks for its minutes too; here it has none (the API's 404 = no data), so no line
    const api = provideApi({ [`/action-items/${id}`]: item, [`/action-items/${id}/committee-origin`]: cm2().origin.data,
      [`/action-items/${id}/meeting`]: null }, { id });
    TestBed.configureTestingModule({ providers: api.providers });
    const f = TestBed.createComponent(ActionDetailComponent);
    f.detectChanges();
    f.detectChanges();
    const host = f.nativeElement as HTMLElement;
    expect(api.requests.filter(r => r.url.endsWith('/committee-origin')).length).toBe(1);
    expect(texts(host, '.wd-merged-header app-committee-origin .co')).toEqual(
      ['From committee — IT Steering Committee (ITC), Meeting 12, Dec 8, 2026, Action 3']);
    const card = host.querySelector('.wd-merged-header')!;
    const origins = [...card.children].map(c => c.tagName.toLowerCase()).filter(t => t.startsWith('app-'));
    expect(origins).toEqual(['app-email-origin', 'app-committee-origin', 'app-meeting-origin']);
    expect(host.querySelector('app-meeting-origin .mo')).toBeNull();
    f.destroy();
  });

  it('MM-5: an item made from minutes names its meeting in the header card, under the committee line, with a link to the meeting', () => {
    const item = cm2().converted.data.actionItem as unknown as Record<string, unknown>;   // a Meeting item
    const id = item['id'] as string;
    const F = mm5();
    const api = provideApi({ [`/action-items/${id}`]: item, [`/action-items/${id}/committee-origin`]: null,
      [`/action-items/${id}/meeting`]: F.itemMeeting.data }, { id });
    TestBed.configureTestingModule({ providers: api.providers });
    const f = TestBed.createComponent(ActionDetailComponent);
    f.detectChanges();
    f.detectChanges();
    const host = f.nativeElement as HTMLElement;
    expect(api.requests.filter(r => r.url.endsWith(`/action-items/${id}/meeting`)).length).toBe(1);
    expect(host.querySelector('app-committee-origin .co')).toBeNull();
    expect(texts(host, '.wd-merged-header app-meeting-origin .mo')).toEqual(
      ['From meeting — Steering committee 12, Meeting no. 12/2026, 1 Dec 2026, Action 5']);
    expect(host.querySelector('app-meeting-origin a')!.getAttribute('href')).toBe(`/projects/${F.ids.project}/meetings/${F.ids.meeting}`);
    f.destroy();
  });

  it('CM-2: an item of another source asks for no committee origin', () => {
    const item = API_ACTION_ITEMS[1];   // Manual
    const id = item['id'] as string;
    const api = provideApi({ [`/action-items/${id}`]: item }, { id });
    TestBed.configureTestingModule({ providers: api.providers });
    const f = TestBed.createComponent(ActionDetailComponent);
    f.detectChanges();
    f.detectChanges();
    expect(item['source']).toBe('manual');
    expect(api.requests.filter(r => r.url.endsWith('/committee-origin'))).toEqual([]);
    expect(api.requests.filter(r => r.url.endsWith('/meeting'))).toEqual([]);   // MM-5: nor its minutes
    expect((f.nativeElement as HTMLElement).querySelector('app-committee-origin .co')).toBeNull();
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
