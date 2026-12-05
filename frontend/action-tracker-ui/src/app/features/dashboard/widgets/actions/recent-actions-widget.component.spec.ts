import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { ActionItem } from '../../../../core/models/action-item.model';
import { API_ACTION_ITEMS } from '../../../../shared/testing/api-fixtures';
import { RecentActionsWidgetComponent } from './recent-actions-widget.component';

describe('RecentActionsWidgetComponent — badges read the JSON the API sends', () => {
  it('shows each row\'s status and priority by name (camelCase strings + codes), none as Unknown', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const f = TestBed.createComponent(RecentActionsWidgetComponent);
    f.componentRef.setInput('state', { data: { items: API_ACTION_ITEMS as unknown as ActionItem[] }, loading: false, failed: false });
    f.detectChanges();
    const read = (sel: string) => [...(f.nativeElement as HTMLElement).querySelectorAll(sel)].map(e => e.textContent!.trim());
    expect(read('table.mini-table app-status-badge .badge')).toEqual(['To Do', 'In Progress', 'In Review', 'Done', 'Overdue', 'Deferred', 'Cancelled']);
    expect(read('table.mini-table app-priority-badge .badge')).toEqual(['Low', 'Medium', 'High', 'Critical', 'Low', 'Medium', 'High']);
  });

  it('shows the due date of an item flagged Overdue as late', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const c = TestBed.createComponent(RecentActionsWidgetComponent).componentInstance;
    expect(API_ACTION_ITEMS.map(i => c.dueDateClass(i as unknown as ActionItem))).toEqual(['', '', '', '', 'due--overdue', '', '']);
  });
});
