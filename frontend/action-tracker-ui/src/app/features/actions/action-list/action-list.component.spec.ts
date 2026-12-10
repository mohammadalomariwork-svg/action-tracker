import { ComponentFixture, TestBed } from '@angular/core/testing';

import { ActionItem } from '../../../core/models/action-item.model';
import { API_ACTION_ITEMS } from '../../../shared/testing/api-fixtures';
import { apiPage, provideApi, texts } from '../../../shared/testing/api-responder';
import { ActionListComponent } from './action-list.component';
import { By } from '@angular/platform-browser';
import { cm2 } from '../../../shared/testing/cm2-fixtures';
import { CommitteeInboxSectionComponent } from './committee-inbox/committee-inbox-section.component';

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

  it('marks an item flagged Overdue even before its planned end has passed (the API flags it)', () => {
    expect(ITEMS[4].isOverdue).toBeTrue();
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

  it('never marks the planned end of a Done, Deferred or Cancelled item, even past it', () => {
    for (const closed of [ITEMS[3], ITEMS[5], ITEMS[6]]) {
      const late = { ...closed, daysUntilDue: -5, isOverdue: false };   // the API never flags them
      const soon = { ...closed, daysUntilDue: 1, isOverdue: false };
      expect(fixture.componentInstance.dueDateClass(late)).withContext(closed.title).toBe('');
      expect(fixture.componentInstance.dueDateClass(soon)).withContext(closed.title).toBe('');
    }
    expect(fixture.componentInstance.dueDateClass({ ...ITEMS[0], daysUntilDue: 1 })).toBe('text-warning fw-semibold');
  });
});

describe('ActionListComponent — the Overdue card and the red rows', () => {
  // Every item 3 days past its planned end, flagged as the API flags it (isOverdue = open only),
  // and the card's count as GET /action-items/my-stats computes it with the same rule.
  const LATE = ITEMS.map(i => ({ ...i, daysUntilDue: -3, isOverdue: i.isOpen }));

  it('shows red rows for open items only, as many as the Overdue card counts', () => {
    const api = provideApi({ '/action-items/my-actions': apiPage(LATE), '/action-items/my-stats': { totalCount: 7, overdueCount: 4 } });
    TestBed.configureTestingModule({ providers: api.providers });
    const fixture = TestBed.createComponent(ActionListComponent);
    fixture.detectChanges();
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    const red = [...[...host.querySelectorAll('table')][0].querySelectorAll('tbody tr')].map(r => r.classList.contains('table-danger'));

    expect(red).toEqual([true, true, true, false, true, false, false]);
    const card = [...host.querySelectorAll('.stat-card')].find(c => c.textContent!.includes('Overdue'))!;
    expect(card.querySelector('.stat-value')!.textContent!.trim()).toBe(String(red.filter(Boolean).length));
    fixture.destroy();
  });
});

describe('ActionListComponent — Print to PDF writes data as text', () => {
  // Every text field of the API's ActionItemResponseDto that the print page shows, carrying markup.
  const HOSTILE = {
    ...API_ACTION_ITEMS[0],
    actionId: 'ACT-<i>1</i>',
    title: '<img src=x onerror="window.__xss=1">Title',
    description: '<script>window.__xss=2</script>',
    workspaceTitle: 'R&D <b>Lab</b>',
    assignees: [{ userId: 'u-17', fullName: '<svg onload=alert(1)>Hessa', email: 'hessa@example.org' }],
    priorityLabel: '<u>Low</u>',
    statusLabel: 'To Do" onmouseover="x',
  } as unknown as ActionItem;

  it('HTML-encodes every value, so none of it becomes markup', () => {
    const api = provideApi({ '/action-items/my-actions': apiPage([HOSTILE]), '/action-items/my-stats': { totalCount: 1 } });
    TestBed.configureTestingModule({ providers: api.providers });
    const fixture = TestBed.createComponent(ActionListComponent);
    fixture.detectChanges();
    let written = '';
    spyOn(window, 'open').and.returnValue({ document: { write: (h: string) => { written = h; }, close: () => {} } } as unknown as Window);
    fixture.componentInstance.printAsPdf();
    fixture.destroy();

    const doc = new DOMParser().parseFromString(written, 'text/html');
    const row = doc.querySelector<HTMLTableRowElement>('tbody tr')!;
    // Only the page's own elements: <strong>, <br>, <small> and the two badge <span>s.
    expect([...row.querySelectorAll('*')].map(e => e.tagName).sort()).toEqual(['BR', 'SMALL', 'SPAN', 'SPAN', 'STRONG', 'TD', 'TD', 'TD', 'TD', 'TD', 'TD', 'TD', 'TD', 'TD']);
    expect([...row.cells].map(c => c.textContent!.trim())).toEqual([
      'ACT-<i>1</i>',
      '<img src=x onerror="window.__xss=1">Title<script>window.__xss=2</script>',
      'R&D <b>Lab</b>',
      '<svg onload=alert(1)>Hessa',
      '<u>Low</u>',
      'To Do" onmouseover="x',
      '40%',
      '2026-12-10',
      '',
    ]);
    expect(row.querySelectorAll('[onmouseover], [onerror], [onload]').length).toBe(0);
    // The page's own script (print, then close) is the only one.
    expect(doc.querySelectorAll('script').length).toBe(1);
    expect(doc.querySelector('script')!.textContent).toContain('window.print()');
  });
});


describe('ActionListComponent — From committees (WO-2026-15 CM-2)', () => {
  const inboxRequests = (api: ReturnType<typeof provideApi>) => api.requests.filter(r => r.url.includes('/committee-inbox'));

  function render(routes: Record<string, unknown>, granted?: readonly string[]) {
    const api = provideApi({ '/action-items/my-actions': apiPage(ITEMS), '/action-items/my-stats': { totalCount: 7 }, ...routes }, {}, granted);
    TestBed.configureTestingModule({ providers: api.providers });
    const fixture = TestBed.createComponent(ActionListComponent);
    fixture.detectChanges();
    fixture.detectChanges();
    return { api, fixture, host: fixture.nativeElement as HTMLElement };
  }
  /** The page's own blocks, without the inbox's (empty) host. */
  const blocks = (host: HTMLElement) => [...host.querySelector('.al-body')!.children]
    .filter(c => c.tagName !== 'APP-COMMITTEE-INBOX-SECTION').map(c => c.className);

  it('nothing in the inbox: one extra request (the count) and the page as it was', () => {
    const empty = render({ '/committee-inbox/count': cm2().countZero.data });
    expect(inboxRequests(empty.api).map(r => r.url.replace(/^.*\/api/, ''))).toEqual(['/committee-inbox/count']);
    const section = empty.host.querySelector<HTMLElement>('app-committee-inbox-section')!;
    expect(section.children.length).toBe(0);
    expect(getComputedStyle(section).display).toBe('contents');
    const withInbox = blocks(empty.host);
    empty.fixture.destroy();
    TestBed.resetTestingModule();

    const without = render({}, ['ActionItems.View', 'ActionItems.Edit']);
    expect(blocks(without.host)).toEqual(withInbox);
    without.fixture.destroy();
  });

  it('without ActionItems.Create: no inbox request and no section', () => {
    const { api, host, fixture } = render({ '/committee-inbox/count': cm2().countThree.data }, ['ActionItems.View', 'ActionItems.Edit']);
    expect(inboxRequests(api)).toEqual([]);
    expect(host.querySelector('app-committee-inbox-section')).toBeNull();
    fixture.destroy();
  });

  it('shows the section above the lists, and an item created from it reloads the lists and the cards', () => {
    const { api, host, fixture } = render({
      '/committee-inbox/count': cm2().countThree.data,
      '/committee-inbox': cm2().pageThree.data,
    });
    const section = host.querySelector('#cmi-section')!;
    expect(section).not.toBeNull();
    // Above the lists: after the cards, before the first list's header.
    const follows = (a: Element, b: Element) => !!(a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING);
    expect(follows(host.querySelector('.stats-bar')!, section)).toBeTrue();
    expect(follows(section, host.querySelector('.al-section-header')!)).toBeTrue();
    expect(host.querySelectorAll('.cmi-row').length).toBe(3);

    const count = (path: string) => api.requests.filter(r => r.url.endsWith(path)).length;
    const before = ['/my-actions', '/my-stats', '/created-by-me'].map(count);
    fixture.debugElement.query(By.directive(CommitteeInboxSectionComponent)).componentInstance.converted.emit(cm2().converted.data);
    fixture.detectChanges();
    expect(['/my-actions', '/my-stats', '/created-by-me'].map(count)).toEqual(before.map(n => n + 1));
    fixture.destroy();
  });
});
