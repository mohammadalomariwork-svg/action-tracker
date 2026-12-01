import { Observable, firstValueFrom, of, throwError } from 'rxjs';
import { PagedResult } from '../../core/models/api-response.model';
import { MAX_PAGES, MAX_PAGE_SIZE, byDueDate, loadAllActionItems, loadAllPages, missingCount, shortfallMessage } from './load-all-pages.util';
import { ActionItemFilter } from '../../core/models/action-item.model';

/** WO-2026-11 P-3: lists that need every record load them page by page (the API caps a page at 100). */
describe('loadAllPages (WO-2026-11 P-3)', () => {
  const rows = (from: number, count: number) => Array.from({ length: count }, (_, i) => ({ id: `A${from + i}` }));
  const page = (items: { id: string }[], totalCount: number, pageNumber: number, pageSize = MAX_PAGE_SIZE): PagedResult<{ id: string }> =>
    ({ items, totalCount, pageNumber, pageSize, totalPages: Math.ceil(totalCount / pageSize), hasNextPage: false, hasPreviousPage: false });

  /** A server holding `total` rows that answers pages of MAX_PAGE_SIZE, recording each request. */
  function server(total: number) {
    const asked: number[] = [];
    const fetch = (n: number): Observable<PagedResult<{ id: string }>> => {
      asked.push(n);
      const from = (n - 1) * MAX_PAGE_SIZE;
      return of(page(rows(from, Math.max(0, Math.min(MAX_PAGE_SIZE, total - from))), total, n));
    };
    return { asked, fetch };
  }

  it('asks the server for its largest page (100)', () => {
    expect(MAX_PAGE_SIZE).toBe(100);
  });

  it('makes one request when everything fits on the first page', async () => {
    const s = server(37);
    const all = await firstValueFrom(loadAllPages(s.fetch));
    expect(s.asked).toEqual([1]);
    expect(all.items.length).toBe(37);
    expect(all.totalCount).toBe(37);
  });

  it('loads every page beyond the first — 250 items are 3 pages, in order', async () => {
    const s = server(250);
    const all = await firstValueFrom(loadAllPages(s.fetch));
    expect(s.asked.sort((a, b) => a - b)).toEqual([1, 2, 3]);
    expect(all.items.length).toBe(250);
    expect(all.items[0].id).toBe('A0');
    expect(all.items[249].id).toBe('A249');
  });

  it('keeps a record that appears on two pages once, and reports the server count', async () => {
    const fetch = (n: number) => of(n === 1
      ? page([{ id: 'A1' }, { id: 'A2' }], 4, 1, 2)
      : page([{ id: 'A2' }, { id: 'A3' }], 4, 2, 2));
    const all = await firstValueFrom(loadAllPages(fetch));
    expect(all.items.map(i => i.id)).toEqual(['A1', 'A2', 'A3']);
    expect(all.totalCount).toBe(4);   // the caller shows "3 of 4"
  });

  it('uses the page size the server answered with', async () => {
    const asked: number[] = [];
    const fetch = (n: number) => { asked.push(n); return of(page(rows((n - 1) * 20, 20), 60, n, 20)); };
    await firstValueFrom(loadAllPages(fetch));
    expect(asked.sort((a, b) => a - b)).toEqual([1, 2, 3]);
  });

  it('stops after the safety limit of pages', async () => {
    const asked: number[] = [];
    const fetch = (n: number) => { asked.push(n); return of(page(rows((n - 1) * 100, 100), 1_000_000, n)); };
    const all = await firstValueFrom(loadAllPages(fetch));
    expect(asked.length).toBe(MAX_PAGES);
    expect(all.items.length).toBe(MAX_PAGES * 100);
    expect(all.totalCount).toBe(1_000_000);   // the shortfall is reported, not hidden
  });

  it('fails as a whole when a page fails (no partial chart passed off as complete)', async () => {
    const fetch = (n: number) => (n === 2 ? throwError(() => new Error('500')) : of(page(rows((n - 1) * 100, 100), 300, n)));
    await expectAsync(firstValueFrom(loadAllPages(fetch))).toBeRejected();
  });

  it('copes with an empty or missing first page', async () => {
    const empty = await firstValueFrom(loadAllPages(() => of(page([], 0, 1))));
    expect(empty).toEqual({ items: [], totalCount: 0 });
    const missing = await firstValueFrom(loadAllPages<{ id: string }>(() => of(null)));
    expect(missing).toEqual({ items: [], totalCount: 0 });
  });
});

describe('loadAllActionItems / byDueDate / shortfall (WO-2026-11 P-3)', () => {
  it('asks for every page of the filter, 100 at a time in creation order, and returns them by due date', async () => {
    const asked: ActionItemFilter[] = [];
    const rows = [
      { id: 'A', dueDate: '2030-06-20T00:00:00' }, { id: 'B', dueDate: '2030-06-10T00:00:00' },
      { id: 'C', dueDate: '2030-06-10T00:00:00' }, { id: 'D', dueDate: '2030-06-01T00:00:00' },
    ];
    const service = {
      getAll: (f: ActionItemFilter) => {
        asked.push(f);
        const items = f.pageNumber === 1 ? rows.slice(0, 2) : rows.slice(2);
        return of({ success: true, message: '', errors: [], data: { items, totalCount: 4, pageNumber: f.pageNumber, pageSize: 2, totalPages: 2, hasNextPage: false, hasPreviousPage: false } });
      },
    };
    const all = await firstValueFrom(loadAllActionItems(service as any, { milestoneId: 'M1' }));
    expect(asked.map(f => f.pageNumber).sort()).toEqual([1, 2]);
    expect(asked.every(f => f.milestoneId === 'M1' && f.pageSize === MAX_PAGE_SIZE && f.sortBy === 'createdAt' && !f.sortDescending)).toBeTrue();
    expect(all.items.map(i => i.id)).toEqual(['D', 'B', 'C', 'A']);   // equal due dates keep their loaded order
    expect(missingCount(all)).toBe(0);
  });

  it('puts items without a due date last', () => {
    expect(byDueDate([{ id: '1', dueDate: null }, { id: '2', dueDate: '2030-01-01T00:00:00' }]).map(i => i.id)).toEqual(['2', '1']);
  });

  it('names a shortfall', () => {
    expect(missingCount({ items: [1, 2], totalCount: 5 })).toBe(3);
    expect(shortfallMessage(229, 230)).toBe('Showing 229 of 230 action items: 1 item could not be loaded. Reload the page to try again.');
    expect(shortfallMessage(2, 5)).toContain('3 items could not be loaded');
  });
});
