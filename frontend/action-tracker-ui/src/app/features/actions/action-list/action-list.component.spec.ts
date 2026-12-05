import { ComponentFixture, TestBed } from '@angular/core/testing';

import { ActionItem } from '../../../core/models/action-item.model';
import { API_ACTION_ITEMS } from '../../../shared/testing/api-fixtures';
import { apiPage, provideApi, texts } from '../../../shared/testing/api-responder';
import { ActionListComponent } from './action-list.component';

const ITEMS = API_ACTION_ITEMS as unknown as ActionItem[];

describe('ActionListComponent — reads the statuses and priorities the API sends', () => {
  let fixture: ComponentFixture<ActionListComponent>;
  let host: HTMLElement;
  let api: ReturnType<typeof provideApi>;

  beforeEach(() => {
    api = provideApi({ '/action-items/my-actions': apiPage(ITEMS), '/action-items/my-stats': { totalCount: 7 } });
    TestBed.configureTestingModule({ providers: api.providers });
    fixture = TestBed.createComponent(ActionListComponent);
    fixture.detectChanges();
    fixture.detectChanges();
    host = fixture.nativeElement;
  });
  afterEach(() => fixture.destroy());

  const rows = () => [...host.querySelectorAll('table')][0].querySelectorAll<HTMLTableRowElement>('tbody tr');
  const classes = (label: string) => [...rows()].map(r =>
    [...r.querySelectorAll('span.badge')].find(b => b.textContent!.trim() === label)?.className).find(Boolean);

  it('colours each badge for its own status and priority', () => {
    expect(rows().length).toBe(7);
    expect(classes('To Do')).toBe('badge bg-secondary');
    expect(classes('In Progress')).toBe('badge bg-primary');
    expect(classes('In Review')).toBe('badge bg-warning text-dark');
    expect(classes('Done')).toBe('badge bg-success');
    expect(classes('Overdue')).toBe('badge bg-danger');
    expect(classes('Critical')).toBe('badge bg-danger');
    expect(classes('Low')).toBe('badge bg-secondary');
  });

  it('marks an item flagged Overdue even before its planned end has passed', () => {
    expect(ITEMS[4].isOverdue).toBeFalse();
    expect([...rows()].map(r => r.classList.contains('table-danger'))).toEqual([false, false, false, false, true, false, false]);
    expect(fixture.componentInstance.dueDateClass(ITEMS[4])).toBe('text-danger fw-semibold');
  });

  it('keeps a Deferred or Cancelled item in its status when it is edited', () => {
    for (const [item, label, code] of [[ITEMS[5], 'Deferred', 6], [ITEMS[6], 'Cancelled', 7]] as const) {
      fixture.componentInstance.openEditActionForm(item);
      fixture.detectChanges();
      expect(fixture.componentInstance.actionForm.status as number).toBe(code);
      expect(fixture.componentInstance.actionForm.priority).toBe(item.priorityCode);
      expect(fixture.componentInstance.editStatusOptions.map(o => o.label)).toEqual(['To Do', 'In Progress', 'In Review', 'Done', 'Overdue', label]);
    }
    fixture.componentInstance.openNewActionForm();
    expect(fixture.componentInstance.editStatusOptions.length).withContext('a new item').toBe(5);
  });

  it('prints every status and priority by name', () => {
    let html = '';
    spyOn(window, 'open').and.returnValue({ document: { write: (h: string) => { html = h; }, close: () => {} } } as unknown as Window);
    fixture.componentInstance.printAsPdf();
    const page = new DOMParser().parseFromString(html, 'text/html').body;
    expect(texts(page, 'tbody td:nth-child(5)')).toEqual(['Low', 'Medium', 'High', 'Critical', 'Low', 'Medium', 'High']);
    expect(texts(page, 'tbody td:nth-child(6)')).toEqual(['To Do', 'In Progress', 'In Review', 'Done', 'Overdue', 'Deferred', 'Cancelled']);
    expect(page.querySelector<HTMLElement>('tbody tr:nth-child(4) td:nth-child(6) span')!.style.background).toBe('rgb(25, 135, 84)');
  });
});
