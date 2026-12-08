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
    // daysUntilDue is worked out on the day the fixtures were generated: pin it a week out,
    // so only the Overdue flag can make a row late.
    expect(API_ACTION_ITEMS.map(i => c.dueDateClass({ ...(i as unknown as ActionItem), daysUntilDue: 7 })))
      .toEqual(['', '', '', '', 'due--overdue', '', '']);
  });

  it('gives a Done, Deferred or Cancelled item past or near its planned end no colour and no note', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const f = TestBed.createComponent(RecentActionsWidgetComponent);
    const [toDo, inProgress, , done, overdue, deferred, cancelled] = API_ACTION_ITEMS as unknown as ActionItem[];
    // As the API sends them: isOverdue only for an open item past its planned end or flagged Overdue.
    const items = [
      { ...done, daysUntilDue: -5 }, { ...done, daysUntilDue: 1 },
      { ...deferred, daysUntilDue: -5 }, { ...cancelled, daysUntilDue: 1 },
      { ...toDo, daysUntilDue: -5, isOverdue: true }, { ...overdue, daysUntilDue: 3, isOverdue: true },
      { ...inProgress, daysUntilDue: 1 },
    ];
    f.componentRef.setInput('state', { data: { items }, loading: false, failed: false });
    f.detectChanges();
    const cells = [...(f.nativeElement as HTMLElement).querySelectorAll('.due-cell')];
    expect(cells.map(c => c.className.replace('due-cell', '').trim()))
      .toEqual(['', '', '', '', 'due--overdue', 'due--overdue', 'due--warning']);
    expect(cells.map(c => c.querySelector('.due-badge')?.textContent!.trim() ?? null))
      .toEqual([null, null, null, null, '5d overdue', 'Overdue', 'Tomorrow']);
  });
});
