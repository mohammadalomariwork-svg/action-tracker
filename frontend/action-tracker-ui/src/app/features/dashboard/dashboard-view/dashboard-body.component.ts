import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDragMove, CdkDropList } from '@angular/cdk/drag-drop';
import { ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

import { DashboardViewWidget, WidgetState } from '../../../models/dashboard-widget.model';
import { RowBox, RowSlot, dropSlot, movedBy, movedInRows } from '../shared/arrange.util';
import { dashboardRows } from '../shared/dashboard-rows.util';
import { WidgetDrill } from '../shared/drilldown.model';
import { EmptyGroupMessage, emptyGroupMessage, emptyGroups } from '../widgets/widget-empty';
import { WidgetHostComponent } from './widget-host.component';

/** What is laid out: a widget, or the one message its whole group gives way to. */
interface Block {
  id: string;
  colSpan: number;
  widget?: DashboardViewWidget;
  message?: EmptyGroupMessage;
}

const LOADING: WidgetState<unknown> = { data: null, loading: true, failed: false };

const ROW_CLASS = {
  full: 'dash-full', halves: 'dash-grid dash-grid--2', thirds: 'dash-grid dash-grid--3',
  'one-two': 'dash-grid dash-grid--1-2', 'two-one': 'dash-grid dash-grid--2-1',
} as const;

/** WO-2026-15 DB-3: while arranging, a row alone is a box of its own too (a drop list needs one to be measured). */
const ARRANGE_ROW_CLASS = { ...ROW_CLASS, full: 'arr-full' } as const;

/** WO-2026-15 DB-3: a widget moved while arranging — the new order of every widget, and which one moved. */
export interface ArrangeMove {
  order: string[];
  movedId: string;
}

/**
 * The widgets of a dashboard laid out in rows (WO-2026-11 D-3, moved out of `DashboardViewComponent` in D-4 so the
 * Dashboards Management preview draws a dashboard exactly as its page does). Rows come from `dashboardRows`;
 * a group of panels with nothing at all to show gives way to one message (`widget-empty.ts`). The host is
 * `display: contents`, so each row is an item of the page's column, as before.
 *
 * WO-2026-15 DB-3: `arranging` (the dashboard page only — never the builder's preview) draws each widget in a cell with
 * a drag handle and Move earlier / Move later buttons, every widget on its own (no group message), its content inert
 * (no drill-down, nothing to focus). The rows are one CDK drop list with sorting off: while a widget is dragged nothing
 * moves (its place keeps a faded copy), an accent edge shows where it will go — the row under the pointer, before the
 * widget it is over on that widget's first half, after it on the second (`dropSlot`) — and the drop puts it there. (CDK's
 * own sorting swaps with whatever lies under the pointer; in rows that re-flow it flipped a widget back.) A drop or a button gives the
 * new order (`moved`), and the page draws it — the rows re-flow through `dashboardRows`, so what is dropped is what is
 * drawn. Nothing is saved here.
 */
@Component({
  selector: 'app-dashboard-body',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, WidgetHostComponent, CdkDropList, CdkDrag, CdkDragHandle],
  template: `
    @if (arranging()) {
      <div class="arr" cdkDropList [cdkDropListSortingDisabled]="true" (cdkDropListDropped)="dropped($event)">
        @for (row of arrangeRows(); track row.id) {
          <div [class]="row.cssClass" class="arr-row">
            @for (block of row.blocks; track block.widget.id) {
              <div class="arr-cell" cdkDrag [cdkDragData]="block.widget.id" [attr.data-arr-id]="block.widget.id"
                   [class]="hintClass(block.widget.id)" (cdkDragMoved)="dragging($event)" (cdkDragEnded)="hint.set(null)">
                <div class="arr-cell__bar">
                  <span class="arr-cell__grip" cdkDragHandle title="Drag to move" aria-hidden="true"><i class="bi bi-grip-vertical"></i></span>
                  <span class="arr-cell__pos" aria-hidden="true">{{ block.position }}</span>
                  <span class="arr-cell__title">{{ titleOf(block.widget) }}</span>
                  <span class="arr-cell__tools">
                    <button type="button" class="btn btn-sm btn-icon arr-btn" data-move="-1" [disabled]="block.position === 1"
                            (click)="move(block.widget, -1)" [attr.aria-label]="'Move ' + titleOf(block.widget) + ' earlier'">
                      <i class="bi bi-arrow-up" aria-hidden="true"></i>
                    </button>
                    <button type="button" class="btn btn-sm btn-icon arr-btn" data-move="1" [disabled]="block.position === widgets().length"
                            (click)="move(block.widget, 1)" [attr.aria-label]="'Move ' + titleOf(block.widget) + ' later'">
                      <i class="bi bi-arrow-down" aria-hidden="true"></i>
                    </button>
                  </span>
                </div>
                <div class="arr-cell__body" inert>
                  <app-widget-host [widget]="block.widget" [dashboardId]="dashboardId()" [state]="stateOf(block.widget)" [note]="noteOf(block.widget)"
                                   [workspaceFilterShown]="workspaceFilterShown()" />
                </div>
              </div>
            }
          </div>
        }
      </div>
    } @else {
      @for (row of rows(); track row.id) {
        <div [class]="row.cssClass">
          @for (block of row.blocks; track block.id) {
            @if (block.widget; as widget) {
              <app-widget-host [widget]="widget" [dashboardId]="dashboardId()" [state]="stateOf(widget)" [note]="noteOf(widget)"
                               [workspaceFilterShown]="workspaceFilterShown()" (drill)="drill.emit($event)" (retry)="retry.emit(widget)" />
            } @else if (block.message; as message) {
              <div class="dash-state">
                <i [class]="message.icon" aria-hidden="true"></i>
                <p>{{ message.text }}</p>
                @if (message.link; as link) {
                  <a class="btn btn-sm btn-outline-primary" [routerLink]="link.route">{{ link.label }}</a>
                }
              </div>
            }
          }
        </div>
      }
    }
  `,
  styleUrl: './dashboard-body.component.scss',
})
export class DashboardBodyComponent {
  /** The widgets to draw, in order. */
  readonly widgets     = input.required<readonly DashboardViewWidget[]>();
  readonly dashboardId = input.required<string>();
  /** Each widget's state by id; a missing one is drawn loading. */
  readonly states      = input.required<ReadonlyMap<string, WidgetState<unknown>>>();
  /** Why a widget has no data (WidgetData.note), by id. */
  readonly notes       = input<ReadonlyMap<string, string | null | undefined>>(new Map());
  /** The page offers or names a workspace (WO-2026-15 DB-1): each widget that does not follow it says so. */
  readonly workspaceFilterShown = input(false);

  /** WO-2026-15 DB-3: draw the widgets to be arranged (the dashboard page only). */
  readonly arranging = input(false);

  readonly drill = output<WidgetDrill>();
  readonly retry = output<DashboardViewWidget>();
  /** WO-2026-15 DB-3: a widget was dropped elsewhere or moved by a button while arranging. */
  readonly moved = output<ArrangeMove>();

  private readonly host     = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);

  readonly rows = computed(() => {
    const widgets  = this.widgets();
    const dataOf   = (id: string) => this.states().get(id)?.data;
    const replaced = emptyGroups(widgets, dataOf);
    const said     = new Set<string>();
    const blocks: Block[] = [];
    for (const widget of widgets) {
      const group = replaced.get(widget.id);
      if (!group) blocks.push({ id: widget.id, colSpan: widget.colSpan, widget });
      else if (!said.has(group)) {
        said.add(group);
        blocks.push({ id: group, colSpan: 3, message: emptyGroupMessage(group, widgets, dataOf) });
      }
    }
    return dashboardRows(blocks).map(row => ({ id: row.items.map(b => b.id).join(), cssClass: ROW_CLASS[row.layout], blocks: row.items }));
  });

  /** WO-2026-15 DB-3: the rows while arranging — every widget on its own, numbered in order. */
  readonly arrangeRows = computed(() => {
    let position = 0;
    return dashboardRows(this.widgets().map(widget => ({ colSpan: widget.colSpan, widget, position: ++position })))
      .map(row => ({ id: row.items.map(b => b.widget.id).join(), cssClass: ARRANGE_ROW_CLASS[row.layout], blocks: row.items }));
  });

  /** Where the dragged widget would go: the edge of the widget it would stand next to. */
  readonly hint = signal<{ id: string; edge: 'top' | 'bottom' | 'left' | 'right' } | null>(null);

  hintClass(id: string): string {
    const hint = this.hint();
    return hint?.id === id ? `arr-cell--hint-${hint.edge}` : '';
  }

  titleOf(widget: DashboardViewWidget): string {
    return widget.customTitle || widget.title;
  }

  /** The rows and their other cells as they stand on the screen (the dragged widget's own place left out). */
  private rowBoxes(movedId: string): { boxes: RowBox[]; ids: string[][] } {
    const rows = [...this.host.nativeElement.querySelectorAll<HTMLElement>('.arr-row')];
    const ids: string[][] = [];
    const boxes = rows.map(row => {
      const cells = [...row.querySelectorAll<HTMLElement>(':scope > .arr-cell')]
        .filter(c => !c.classList.contains('cdk-drag-placeholder') && c.dataset['arrId'] !== movedId);
      ids.push(cells.map(c => c.dataset['arrId']!));
      const r = row.getBoundingClientRect();
      return { top: r.top, height: r.height, width: r.width, cells: cells.map(c => c.getBoundingClientRect()) };
    });
    return { boxes, ids };
  }

  /** While dragging: the edge where the widget would land, from the pointer. */
  dragging(event: CdkDragMove): void {
    const movedId = event.source.data as string;
    const { boxes, ids } = this.rowBoxes(movedId);
    const slot = dropSlot(boxes, event.pointerPosition);
    const row = boxes[slot.row];
    if (!row || row.cells.length === 0) { this.hint.set(null); return; }
    const before = slot.index < row.cells.length;
    const cell = row.cells[before ? slot.index : row.cells.length - 1];
    const across = cell.width >= row.width * 0.9;
    this.hint.set({ id: ids[slot.row][before ? slot.index : row.cells.length - 1],
      edge: before ? (across ? 'top' : 'left') : (across ? 'bottom' : 'right') });
  }

  /** A drop: the widget goes where the pointer is (`dropSlot`), the rest keep their order. */
  dropped(event: CdkDragDrop<unknown>): void {
    this.hint.set(null);
    const movedId = event.item.data as string;
    const { boxes } = this.rowBoxes(movedId);
    this.dropTo(movedId, dropSlot(boxes, event.dropPoint));
  }

  /** Moves a widget to a place in the rows (its own place left out of the count); nothing when it stays where it was. */
  dropTo(movedId: string, to: RowSlot): void {
    const rows = this.arrangeRows().map(row => row.blocks.map(b => b.widget.id));
    const fromRow = rows.findIndex(row => row.includes(movedId));
    if (fromRow < 0) return;
    const order = movedInRows(rows, { row: fromRow, index: rows[fromRow].indexOf(movedId) }, to);
    if (order.join() === rows.flat().join()) return;
    this.moved.emit({ order, movedId });
  }

  /** Move earlier / Move later: one place; the focus stays on the button used (the other one at either end). */
  move(widget: DashboardViewWidget, by: -1 | 1): void {
    const ids = this.widgets().map(w => w.id);
    const index = ids.indexOf(widget.id);
    const order = movedBy(ids, index, by);
    if (order.join() === ids.join()) return;
    this.moved.emit({ order, movedId: widget.id });
    afterNextRender(() => {
      const cell = this.host.nativeElement.querySelector(`[data-arr-id="${widget.id}"]`);
      const button = cell?.querySelector<HTMLButtonElement>(`[data-move="${by}"]`);
      (button && !button.disabled ? button : cell?.querySelector<HTMLButtonElement>(`[data-move="${-by}"]`))?.focus();
    }, { injector: this.injector });
  }

  stateOf(widget: DashboardViewWidget): WidgetState<unknown> {
    return this.states().get(widget.id) ?? LOADING;
  }

  noteOf(widget: DashboardViewWidget): string | null {
    return this.notes().get(widget.id) ?? null;
  }
}
