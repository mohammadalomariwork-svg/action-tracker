import { moveItemInArray, transferArrayItem } from '@angular/cdk/drag-drop';

import { dashboardRows } from './dashboard-rows.util';
import { dropSlot, movedBy, movedInRows, movedSentence, movedTo, placeIndex, withSubsetOrder } from './arrange.util';

describe('arrange.util (WO-2026-15 DB-3)', () => {
  const rows = [['a'], ['b', 'c'], ['d', 'e']];

  it('a drop in the same row is moveItemInArray, read row after row', () => {
    const row = [...rows[1]];
    moveItemInArray(row, 0, 1);
    expect(movedInRows(rows, { row: 1, index: 0 }, { row: 1, index: 1 })).toEqual(['a', ...row, 'd', 'e']);
    expect(movedInRows(rows, { row: 1, index: 0 }, { row: 1, index: 1 })).toEqual(['a', 'c', 'b', 'd', 'e']);
  });

  it('a drop in another row is transferArrayItem, read row after row', () => {
    const from = [...rows[2]];
    const to = [...rows[0]];
    transferArrayItem(from, to, 1, 0);
    expect(movedInRows(rows, { row: 2, index: 1 }, { row: 0, index: 0 })).toEqual([...to, 'b', 'c', ...from]);
    expect(movedInRows(rows, { row: 0, index: 0 }, { row: 2, index: 2 })).toEqual(['b', 'c', 'd', 'e', 'a']);
    expect(movedInRows(rows, { row: 0, index: 0 }, { row: 1, index: 1 })).toEqual(['b', 'a', 'c', 'd', 'e']);
  });

  it('clamps a place outside the rows and ignores an item that is not there', () => {
    expect(movedInRows(rows, { row: 0, index: 0 }, { row: 9, index: 9 })).toEqual(['b', 'c', 'd', 'e', 'a']);
    expect(movedInRows(rows, { row: 5, index: 0 }, { row: 0, index: 0 })).toEqual(['a', 'b', 'c', 'd', 'e']);
    expect(movedInRows(rows, { row: 1, index: -1 }, { row: 0, index: 0 })).toEqual(['a', 'b', 'c', 'd', 'e']);
  });

  it('one step earlier or later, unchanged at either end', () => {
    expect(movedBy(['a', 'b', 'c'], 1, -1)).toEqual(['b', 'a', 'c']);
    expect(movedBy(['a', 'b', 'c'], 1, 1)).toEqual(['a', 'c', 'b']);
    expect(movedBy(['a', 'b', 'c'], 0, -1)).toEqual(['a', 'b', 'c']);
    expect(movedBy(['a', 'b', 'c'], 2, 1)).toEqual(['a', 'b', 'c']);
    expect(movedTo(['a', 'b', 'c'], 0, 2)).toEqual(['b', 'c', 'a']);
  });

  /**
   * Everything a drag can do, the keyboard can do: for every widget and every place it can be dropped in the drawn
   * rows, pressing Move earlier / Move later the number of places between reaches the same order.
   */
  it('every drop in the drawn rows is reached by Move earlier / Move later', () => {
    const widgets = [
      { id: 'stats', colSpan: 3 }, { id: 'status', colSpan: 1 }, { id: 'priority', colSpan: 2 },
      { id: 'due', colSpan: 2 }, { id: 'age', colSpan: 1 }, { id: 'tags', colSpan: 2 }, { id: 'ws', colSpan: 2 },
    ];
    const drawn = dashboardRows(widgets).map(r => r.items);
    let checked = 0;
    drawn.forEach((row, r) => row.forEach((_, i) => {
      for (let tr = 0; tr < drawn.length; tr++) {
        const places = drawn[tr].length + (tr === r ? 0 : 1);
        for (let ti = 0; ti < places; ti++) {
          const dropped = movedInRows(drawn, { row: r, index: i }, { row: tr, index: ti });
          const id = drawn[r][i].id;
          let keys = [...widgets];
          let at = keys.findIndex(w => w.id === id);
          const target = dropped.findIndex(w => w.id === id);
          while (at !== target) {
            keys = movedBy(keys, at, at < target ? 1 : -1);
            at += at < target ? 1 : -1;
          }
          expect(keys.map(w => w.id)).withContext(`${id} → row ${tr + 1}, place ${ti + 1}`).toEqual(dropped.map(w => w.id));
          checked++;
        }
      }
    }));
    expect(checked).toBeGreaterThan(40);
  });

  it('puts a subset in a new order and leaves every other item where it was', () => {
    const all = ['a', 'off1', 'b', 'c', 'off2'];
    const drawn = (x: string) => !x.startsWith('off');
    expect(withSubsetOrder(all, drawn, ['c', 'a', 'b'])).toEqual(['c', 'off1', 'a', 'b', 'off2']);
    expect(withSubsetOrder(all, drawn, ['a', 'b', 'c'])).toEqual(all);
  });

  it('places a dragged widget by the pointer: first half before a cell, second half after it', () => {
    const full = [{ left: 0, top: 0, width: 1000, height: 200 }];                     // a lone, full-width widget
    expect(placeIndex(full, 1000, { x: 30, y: 20 })).withContext('top half → before').toBe(0);
    expect(placeIndex(full, 1000, { x: 30, y: 150 })).withContext('bottom half → after').toBe(1);
    expect(placeIndex(full, 1000, { x: 900, y: 20 })).withContext('the side does not matter').toBe(0);
    const sideBySide = [{ left: 0, top: 0, width: 330, height: 300 }, { left: 345, top: 0, width: 655, height: 300 }];
    expect(placeIndex(sideBySide, 1000, { x: 100, y: 280 })).toBe(0);
    expect(placeIndex(sideBySide, 1000, { x: 200, y: 20 })).toBe(1);
    expect(placeIndex(sideBySide, 1000, { x: 600, y: 150 })).toBe(1);
    expect(placeIndex(sideBySide, 1000, { x: 900, y: 150 })).toBe(2);
    const wrapped = [{ left: 0, top: 0, width: 490, height: 200 }, { left: 510, top: 0, width: 490, height: 200 }, { left: 0, top: 220, width: 490, height: 200 }];
    expect(placeIndex(wrapped, 1000, { x: 900, y: 100 })).withContext('right of the second, above the third').toBe(2);
    expect(placeIndex(wrapped, 1000, { x: 400, y: 300 })).withContext('past the middle of the third').toBe(3);
    const stacked = [{ left: 0, top: 0, width: 343, height: 200 }, { left: 0, top: 216, width: 343, height: 200 }];
    expect(placeIndex(stacked, 343, { x: 300, y: 50 })).withContext('narrow screen: by height').toBe(0);
    expect(placeIndex(stacked, 343, { x: 10, y: 150 })).toBe(1);
    expect(placeIndex(stacked, 343, { x: 10, y: 400 })).toBe(2);
  });

  it('a drop goes to the row under the pointer, else the nearest — the end of one row is the start of the next', () => {
    const rows = [
      { top: 0, height: 200, width: 1000, cells: [{ left: 0, top: 0, width: 1000, height: 200 }] },
      { top: 220, height: 300, width: 1000, cells: [{ left: 0, top: 220, width: 330, height: 300 }, { left: 345, top: 220, width: 655, height: 300 }] },
    ];
    expect(dropSlot(rows, { x: 40, y: 15 })).toEqual({ row: 0, index: 0 });
    expect(dropSlot(rows, { x: 40, y: 150 })).toEqual({ row: 0, index: 1 });
    expect(dropSlot(rows, { x: 600, y: 300 })).toEqual({ row: 1, index: 1 });
    expect(dropSlot(rows, { x: 700, y: 300 })).withContext("past the second widget's middle").toEqual({ row: 1, index: 2 });
    expect(dropSlot(rows, { x: 900, y: 600 })).withContext('below every row: the end').toEqual({ row: 1, index: 2 });
    expect(dropSlot(rows, { x: 40, y: -50 })).withContext('above every row: the start').toEqual({ row: 0, index: 0 });
    expect(dropSlot(rows, { x: 40, y: 205 })).withContext('in the gap: the nearer row').toEqual({ row: 0, index: 1 });
    expect(dropSlot(rows, { x: 40, y: 216 })).toEqual({ row: 1, index: 0 });
    expect(dropSlot([], { x: 0, y: 0 })).toEqual({ row: 0, index: 0 });
  });

  it('says where the widget went', () => {
    expect(movedSentence('Action items by status', 2, 5)).toBe('Moved Action items by status to position 2 of 5.');
  });
});
