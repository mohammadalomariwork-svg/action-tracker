/**
 * WO-2026-15 DB-3 — reordering a dashboard's widgets by dragging and with the keyboard, on the dashboard page (each
 * user's own order) and on the builder's "As drawn" rows. Pure: the order is one list; the rows are what
 * `dashboardRows` lays out from it, so what is dropped is what is drawn. Each row is a CDK drop list connected to the
 * others; a drop names the row and the place in it, and the order is the rows read one after the other.
 */

/** A place in the rows: the row and the position in it (CDK's `currentIndex`: where the item sits after the drop). */
export interface RowSlot {
  row: number;
  index: number;
}

/**
 * The order after an item is taken from `from` and dropped at `to` — as CDK's `moveItemInArray` (same row) or
 * `transferArrayItem` (another row) would leave the rows, read one after the other.
 */
export function movedInRows<T>(rows: readonly (readonly T[])[], from: RowSlot, to: RowSlot): T[] {
  const copy = rows.map(row => [...row]);
  const source = copy[from.row];
  if (!source || from.index < 0 || from.index >= source.length) return copy.flat();
  const [item] = source.splice(from.index, 1);
  const target = copy[Math.max(0, Math.min(to.row, copy.length - 1))];
  target.splice(Math.max(0, Math.min(to.index, target.length)), 0, item);
  return copy.flat();
}

/** The list with the item at `from` moved to `to` (both clamped). */
export function movedTo<T>(list: readonly T[], from: number, to: number): T[] {
  const copy = [...list];
  if (from < 0 || from >= copy.length) return copy;
  const [item] = copy.splice(from, 1);
  copy.splice(Math.max(0, Math.min(to, copy.length)), 0, item);
  return copy;
}

/** One place earlier (-1) or later (1) — the keyboard's Move earlier / Move later; unchanged at either end. */
export function movedBy<T>(list: readonly T[], index: number, by: -1 | 1): T[] {
  const to = index + by;
  return to < 0 || to >= list.length ? [...list] : movedTo(list, index, to);
}

/**
 * `all` with the items for which `inSubset` holds put in `order` (the same items, another order), every other item
 * keeping its place — the builder's rows show only the widgets that are drawn, its list holds them all.
 */
export function withSubsetOrder<T>(all: readonly T[], inSubset: (item: T) => boolean, order: readonly T[]): T[] {
  const next = [...order];
  return all.map(item => (inSubset(item) ? next.shift() ?? item : item));
}

/** A cell's box on the screen (`DOMRect`'s fields used here). */
export interface CellBox {
  left: number;
  top: number;
  width: number;
  height: number;
}

/**
 * Where a dragged widget goes in a row: the number of its other cells that come before the pointer. A cell comes before
 * when the pointer is below it, or level with it and past its middle — its vertical middle when the cell takes (nearly)
 * the whole row (a lone widget, or cells stacked on a narrow screen), its horizontal middle when cells stand side by side.
 * So a widget dropped on the first half of another goes before it, on the second half after it.
 */
export function placeIndex(cells: readonly CellBox[], rowWidth: number, pointer: { x: number; y: number }): number {
  return cells.filter(c => {
    if (pointer.y > c.top + c.height) return true;
    if (pointer.y < c.top) return false;
    return c.width >= rowWidth * 0.9 ? pointer.y > c.top + c.height / 2 : pointer.x > c.left + c.width / 2;
  }).length;
}

/** A row on the screen with its cells — the dragged widget's own cell left out. */
export interface RowBox {
  top: number;
  height: number;
  width: number;
  cells: CellBox[];
}

/**
 * Where a widget dropped at `pointer` goes: the row the pointer is in — or, between or outside the rows, the nearest one
 * (the end of one row and the start of the next are the same place in the order) — and `placeIndex` in it.
 */
export function dropSlot(rows: readonly RowBox[], pointer: { x: number; y: number }): RowSlot {
  if (rows.length === 0) return { row: 0, index: 0 };
  let row = rows.findIndex(r => pointer.y >= r.top && pointer.y <= r.top + r.height);
  if (row < 0) {
    let distance = Infinity;
    rows.forEach((r, i) => {
      const d = pointer.y < r.top ? r.top - pointer.y : pointer.y - (r.top + r.height);
      if (d < distance) { distance = d; row = i; }
    });
  }
  return { row, index: placeIndex(rows[row].cells, rows[row].width, pointer) };
}

/** The live region's sentence after a move. */
export function movedSentence(title: string, position: number, count: number): string {
  return `Moved ${title} to position ${position} of ${count}.`;
}
