import { Observable, forkJoin, map, of, switchMap } from 'rxjs';
import { PagedResult } from '../../../../core/models/api-response.model';

/**
 * The server's largest page for list requests (`ActionItemFilterDto.PageSize` caps
 * anything larger at 100). Before WO-2026-11 P-3 the Gantt asked for 500 in one
 * request and silently showed only the first 100 items.
 */
export const GANTT_PAGE_SIZE = 100;

/** Safety stop: never more than this many page requests for one chart (10,000 items). */
export const GANTT_MAX_PAGES = 100;

/** Everything the pages held, and how many records the server counted. */
export interface AllPages<T> {
  items: T[];
  totalCount: number;
}

/**
 * Loads every page of a list: the first page tells how many there are, the rest
 * are requested together. Records are de-duplicated by `id` (a record that moves
 * between pages while they load is kept once), in page order. The caller compares
 * `items.length` with `totalCount` and says so when they differ — never a silent cut.
 */
export function loadAllPages<T extends { id: string }>(
  fetchPage: (pageNumber: number) => Observable<PagedResult<T> | null | undefined>,
): Observable<AllPages<T>> {
  return fetchPage(1).pipe(
    switchMap(first => {
      const totalCount = first?.totalCount ?? first?.items?.length ?? 0;
      const pageSize = Math.max(1, first?.pageSize ?? GANTT_PAGE_SIZE);
      const pages = Math.min(GANTT_MAX_PAGES, Math.ceil(totalCount / pageSize));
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
