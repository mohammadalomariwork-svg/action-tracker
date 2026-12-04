import { dashboardRows } from './dashboard-rows.util';

// WO-2026-11 D-3: how a dashboard's widths (1–3) become rows. The four standard dashboards
// (SystemDashboards.cs) rely on it to look as the old pages did.
describe('dashboardRows', () => {
  const layout = (...spans: number[]) =>
    dashboardRows(spans.map(colSpan => ({ colSpan }))).map(r => `${r.layout}:${r.items.map(i => i.colSpan).join('+')}`);

  it('a 3-wide block has its own row; three 1-wide share one; two 2-wide share one half and half', () => {
    expect(layout(3, 2, 2, 1, 1, 1, 2, 2)).toEqual(['full:3', 'halves:2+2', 'thirds:1+1+1', 'halves:2+2']);
  });

  it('a third beside two thirds keeps its width, on either side', () => {
    expect(layout(1, 2, 2, 1)).toEqual(['one-two:1+2', 'two-one:2+1']);
  });

  it('a row always fills its width: a lone block takes it all, two thirds become halves', () => {
    expect(layout(1)).toEqual(['full:1']);
    expect(layout(2, 3)).toEqual(['full:2', 'full:3']);
    expect(layout(1, 1, 3)).toEqual(['halves:1+1', 'full:3']);
  });

  it('a block that does not fit starts the next row — order never changes', () => {
    expect(layout(1, 1, 2, 2)).toEqual(['halves:1+1', 'halves:2+2']);
    expect(layout(2, 2, 2)).toEqual(['halves:2+2', 'full:2']);
    expect(layout(1, 2, 1, 1)).toEqual(['one-two:1+2', 'halves:1+1']);
  });

  it('takes a width outside 1–3 as the nearest', () => {
    expect(layout(0, 1, 1)).toEqual(['thirds:0+1+1']);
    expect(layout(2, 9)).toEqual(['full:2', 'full:9']);
  });

  it('nothing to lay out is no rows', () => expect(dashboardRows([])).toEqual([]));
});
