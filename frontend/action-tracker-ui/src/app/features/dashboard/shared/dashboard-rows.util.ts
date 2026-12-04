/** How a row's widgets share its width (classes of _dash-page.scss). */
export type RowLayout = 'full' | 'halves' | 'thirds' | 'one-two' | 'two-one';

export interface DashboardRow<T> {
  layout: RowLayout;
  items: T[];
}

/**
 * Lays a dashboard's blocks out in rows, in their order (WO-2026-11 D-3; the widths
 * SystemDashboards.cs stores). A block is 1 (a third), 2 or 3 (the whole row) wide;
 * two 2-wide blocks next to each other share a row half and half, and a row always
 * fills its width — so a lone block takes it all.
 */
export function dashboardRows<T extends { colSpan: number }>(blocks: readonly T[]): DashboardRow<T>[] {
  const rows: T[][] = [];
  for (const block of blocks) {
    const row = rows.at(-1);
    if (row && fits(row, block)) row.push(block);
    else rows.push([block]);
  }
  return rows.map(items => ({ layout: layoutOf(items), items }));
}

const span = (block: { colSpan: number }): number => Math.min(3, Math.max(1, block.colSpan));

function fits(row: readonly { colSpan: number }[], next: { colSpan: number }): boolean {
  const used = row.reduce((sum, b) => sum + span(b), 0);
  return used + span(next) <= 3 || (row.length === 1 && used === 2 && span(next) === 2);
}

function layoutOf(items: readonly { colSpan: number }[]): RowLayout {
  if (items.length === 1) return 'full';
  if (items.length === 3) return 'thirds';
  const [first, second] = items.map(span);
  if (first === second) return 'halves';
  return first < second ? 'one-two' : 'two-one';
}
