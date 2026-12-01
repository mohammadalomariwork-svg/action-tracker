import { Observable, forkJoin, map, of, switchMap } from 'rxjs';
import { PagedResult } from '../../core/models/api-response.model';
import { ActionItem, ActionItemFilter } from '../../core/models/action-item.model';
import { ActionItemService } from '../../core/services/action-item.service';

/**
 * Loading every record of a paged list (WO-2026-11 P-3).
 *
 * The API's list endpoints cap a page at 100 records (`ActionItemFilterDto.PageSize`
 * cuts anything larger to 100). Before P-3 the Gantt asked for 500, the List view's
 * "Expand all" for 500, its per-milestone list for 200 and the project page's
 * "every item Done or Cancelled" check for 500 — each silently worked on the first
 * 100 items. A screen that needs every record loads them with {@link loadAllPages}
 * and, when fewer arrive than the server counted, says so (never a silent cut).
 */

/** The API's largest page. */
export const MAX_PAGE_SIZE = 100;

/** Safety stop: never more than this many page requests for one list (10,000 records). */
export const MAX_PAGES = 100;

/** Everything the pages held, and how many records the server counted. */
export interface AllPages<T> {
  items: T[];
  totalCount: number;
}

/** How many records the server counted that did not arrive (0 when the list is complete). */
export function missingCount(all: AllPages<unknown>): number {
  return Math.max(0, all.totalCount - all.items.length);
}

/**
 * Loads every page of a list: the first page tells how many there are, the rest
 * are requested together. Records are de-duplicated by `id` (a record that moves
 * between pages while they load is kept once), in page order. A failed page fails
 * the whole load.
 */
export function loadAllPages<T extends { id: string }>(
  fetchPage: (pageNumber: number) => Observable<PagedResult<T> | null | undefined>,
): Observable<AllPages<T>> {
  return fetchPage(1).pipe(
    switchMap(first => {
      const totalCount = first?.totalCount ?? first?.items?.length ?? 0;
      const pageSize = Math.max(1, first?.pageSize ?? MAX_PAGE_SIZE);
      const pages = Math.min(MAX_PAGES, Math.ceil(totalCount / pageSize));
      const rest = Array.from({ length: Math.max(0, pages - 1) }, (_, i) => fetchPage(i + 2));
      const all$ = rest.length ? forkJoin(rest) : of([] as (PagedResult<T> | null | undefined)[]);
      return all$.pipe(map(more => {
        const seen = new Set<string>();
        const items: T[] = [];
        for (const page of [first, ...more]) {
          for (const item of page?.items ?? []) {
            if (seen.has(item.id)) continue;
            seen.add(item.id);
            items.push(item);
          }
        }
        return { items, totalCount };
      }));
    }),
  );
}

/**
 * Every action item matching the filter (e.g. `{ projectId }` or `{ milestoneId }`), in
 * due-date order. Pages by creation time — the API's due-date sort has no tie-breaker, so
 * items with the same due date could repeat or go missing between pages.
 */
export function loadAllActionItems(
  service: Pick<ActionItemService, 'getAll'>,
  filter: Omit<ActionItemFilter, 'pageNumber' | 'pageSize' | 'sortBy' | 'sortDescending'>,
): Observable<AllPages<ActionItem>> {
  return loadAllPages<ActionItem>(pageNumber => service.getAll({
    ...filter,
    pageNumber,
    pageSize: MAX_PAGE_SIZE,
    sortBy: 'createdAt',
    sortDescending: false,
  }).pipe(map(res => res.data))).pipe(map(all => ({ ...all, items: byDueDate(all.items) })));
}

/** Due date ascending; equal or missing due dates keep their order. */
export function byDueDate<T extends { dueDate?: string | null }>(items: T[]): T[] {
  const time = (a: T) => (a.dueDate ? new Date(a.dueDate).getTime() : Number.POSITIVE_INFINITY);
  return items.map((a, i) => ({ a, i }))
    .sort((x, y) => (time(x.a) - time(y.a)) || (x.i - y.i))
    .map(x => x.a);
}

/** "Showing 230 of 231 action items: 1 item could not be loaded." — for the notices. */
export function shortfallMessage(shown: number, total: number, noun = 'action items'): string {
  const missing = Math.max(0, total - shown);
  return `Showing ${shown} of ${total} ${noun}: ${missing} ${missing === 1 ? 'item' : 'items'} could not be loaded. Reload the page to try again.`;
}
