import { TestBed } from '@angular/core/testing';

import { DashboardDraft, draftFrom, isDrawn, layoutRows } from './dashboard-draft';
import { LayoutEditorComponent } from './layout-editor.component';
import { d4 } from './testing/dashboard-admin-fixtures';

/**
 * WO-2026-15 DB-3 — the builder's "As drawn" rows take drops: each row is a drop list connected to the others, and a
 * drop there changes the same draft order as the list (a widget that is not drawn keeps its place in the list). The
 * list's Move earlier / later buttons stay the keyboard's way. Responses: `api-fixtures-d4.json` (generated).
 */
describe('LayoutEditorComponent — dropping on the drawn rows (WO-2026-15 DB-3)', () => {
  function setup(editable: boolean, off = 1): { component: LayoutEditorComponent; host: HTMLElement; draft: () => DashboardDraft } {
    const fx = d4();
    const start = draftFrom(fx.detail);
    // One widget switched off: in the list, not in the rows.
    start.widgets = start.widgets.map((w, i) => i === off ? { ...w, isVisible: false } : w);
    TestBed.configureTestingModule({});
    const fixture = TestBed.createComponent(LayoutEditorComponent);
    fixture.componentRef.setInput('draft', start);
    fixture.componentRef.setInput('catalog', fx.catalog);
    fixture.componentRef.setInput('editable', editable);
    fixture.detectChanges();
    return { component: fixture.componentInstance, host: fixture.nativeElement as HTMLElement, draft: () => fixture.componentInstance.draft() };
  }

  it('makes each drawn row a drop list with a grip on each block, only while the layout can change', () => {
    const { host, draft } = setup(true);
    const rows = layoutRows(draft());
    expect(host.querySelectorAll('.le-grid .le-row.cdk-drop-list').length).toBe(rows.length);
    expect(host.querySelectorAll('.le-grid .le-block .le-block__grip').length).toBe(draft().widgets.filter(isDrawn).length);
    expect(host.querySelector('.le-rows .le-hint')!.textContent).toContain('Drag a widget here to move it');

    TestBed.resetTestingModule();
    const locked = setup(false);
    expect(locked.host.querySelector('.le-block__grip')).toBeNull();
    expect(locked.host.querySelector('.le-rows .le-hint')!.textContent).not.toContain('Drag a widget here');
  });

  it('a drop on the rows reorders the drawn widgets in the draft and leaves a widget that is not drawn where it was', () => {
    const { component, draft } = setup(true);
    const before = draft().widgets;
    const off = before[1];
    const rows = layoutRows(draft()).map(r => r.items);
    const lastRow = rows.length - 1;
    const last = rows[lastRow][rows[lastRow].length - 1];

    component.droppedInRows({
      previousContainer: { data: lastRow }, container: { data: 0 }, previousIndex: rows[lastRow].length - 1, currentIndex: 0,
      item: { data: last.uid },
    } as never);

    const after = draft().widgets;
    expect(after.length).toBe(before.length);
    expect(after[1]).toBe(off, 'the switched-off widget keeps its place in the list');
    expect(after.filter(isDrawn)[0].uid).toBe(last.uid);
    expect(after.filter(isDrawn).map(w => w.uid))
      .toEqual([last.uid, ...before.filter(isDrawn).map(w => w.uid).filter(u => u !== last.uid)]);
    const position = after.findIndex(w => w.uid === last.uid) + 1;
    expect(component.status()).toBe(`Moved ${component.titleOf(last)} to position ${position} of ${after.length}.`);
  });

  it('changes nothing when the layout cannot change, or the widget is dropped where it was', () => {
    const { component, draft } = setup(false);
    const before = draft();
    component.droppedInRows({ previousContainer: { data: 1 }, container: { data: 0 }, previousIndex: 0, currentIndex: 0, item: { data: 'x' } } as never);
    expect(draft()).toBe(before);

    TestBed.resetTestingModule();
    const open = setup(true);
    const same = open.draft();
    open.component.droppedInRows({ previousContainer: { data: 0 }, container: { data: 0 }, previousIndex: 0, currentIndex: 0, item: { data: 'x' } } as never);
    expect(open.draft()).toBe(same);
  });
});
