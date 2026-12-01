import { Observable, firstValueFrom, of, throwError } from 'rxjs';
import { PagedResult } from '../../../../core/models/api-response.model';
import { GANTT_MAX_PAGES, GANTT_PAGE_SIZE, loadAllPages } from './gantt-data';

/** WO-2026-11 P-3: the Gantt loads every action item of the project, page by page. */
describe('loadAllPages (WO-2026-11 P-3)', () => {
  const rows = (from: number, count: number) => Array.from({ length: count }, (_, i) => ({ id: `A${from + i}` }));
  const page = (items: { id: string }[], totalCount: number, pageNumber: number, pageSize = GANTT_PAGE_SIZE): PagedResult<{ id: string }> =>
    ({ items, totalCount, pageNumber, pageSize, totalPages: Math.ceil(totalCount / pageSize), hasNextPage: false, hasPreviousPage: false });

  /** A server holding `total` rows that answers pages of GANTT_PAGE_SIZE, recording each request. */
  function server(total: number) {
    const asked: number[] = [];
    const fetch = (n: number): Observable<PagedResult<{ id: string }>> => {
      asked.push(n);
      const from = (n - 1) * GANTT_PAGE_SIZE;
      return of(page(rows(from, Math.max(0, Math.min(GANTT_PAGE_SIZE, total - from))), total, n));
    };
    return { asked, fetch };
  }

  it('asks the server for its largest page (100)', () => {
    expect(GANTT_PAGE_SIZE).toBe(100);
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
    expect(asked.length).toBe(GANTT_MAX_PAGES);
    expect(all.items.length).toBe(GANTT_MAX_PAGES * 100);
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
