import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDragPlaceholder, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, input, model, output, signal } from '@angular/core';

import { WidgetCatalogItem, WidgetCategoryName } from '../../../models/dashboard-admin.model';
import { movedInRows, movedSentence, withSubsetOrder } from '../../dashboard/shared/arrange.util';
import {
  CATEGORY_LABEL, CATEGORY_ORDER, DashboardDraft, DraftWidget, MAX_WIDGETS, isDrawn, layoutRows, moved, newWidget,
  rowWidths, spanLabel,
} from './dashboard-draft';

/**
 * The builder's Layout part (WO-2026-11 D-4). Left, the palette: the catalogue grouped by category; a widget is
 * added by dragging it into the list or with its Add button.
 * Middle, the widgets in order: drag to reorder, or Move earlier / later, the width (a third, two thirds, the whole
 * row), Settings and Remove — every control a button, so a layout can be built without dragging. Right, "As drawn":
 * the rows a viewer who sees every widget gets, from the renderer's own `dashboardRows` — a lone widget fills its
 * row, two 2-wide widgets share one. Nothing here saves; the builder's Save does.
 *
 * WO-2026-15 DB-3: the "As drawn" rows take drops too — each row a drop list connected to the others — and a drop there
 * changes the same draft order as the list (widgets that are not drawn keep their places in it). The list's Move
 * earlier / later buttons do everything a drop does.
 */
@Component({
  selector: 'app-layout-editor',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkDropList, CdkDropListGroup, CdkDrag, CdkDragHandle, CdkDragPlaceholder],
  templateUrl: './layout-editor.component.html',
  styleUrl: './layout-editor.component.scss',
})
export class LayoutEditorComponent {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);

  readonly draft     = model.required<DashboardDraft>();
  readonly catalog   = input<WidgetCatalogItem[] | null>(null);
  /** The layout can change (DashboardManagement.Edit, not a system dashboard). */
  readonly editable  = input(false);
  /** Why it cannot (shown instead of the palette). */
  readonly lockedNote = input<string | null>(null);

  /** Settings of a widget, by its uid. */
  readonly openSettings = output<{ uid: string; trigger: HTMLElement | null }>();

  readonly status = signal('');

  readonly maxWidgets = MAX_WIDGETS;
  readonly spans = [1, 2, 3];
  readonly spanLabel = spanLabel;

  readonly groups = computed(() => {
    const list = this.catalog() ?? [];
    return CATEGORY_ORDER.map(category => ({
      category, label: CATEGORY_LABEL[category], items: list.filter(i => i.category === category),
    })).filter(g => g.items.length > 0);
  });

  private readonly byKey = computed(() => new Map((this.catalog() ?? []).map(i => [i.key as string, i])));

  readonly full = computed(() => this.draft().widgets.length >= MAX_WIDGETS);

  /** The rows as drawn, with each block's share of the row. */
  readonly rows = computed(() => layoutRows(this.draft()).map((row, r) => {
    const widths = rowWidths(row.layout);
    return { id: `${r}:${row.items.map(i => i.uid).join()}`, items: row.items.map((w, i) => ({ widget: w, width: widths[i] })) };
  }));

  readonly offCount = computed(() => this.draft().widgets.filter(w => !isDrawn(w)).length);
  readonly hasAudience = computed(() => this.draft().widgets.some(w => w.audience.length > 0));

  titleOf(w: DraftWidget): string {
    return w.title.trim() || this.byKey().get(w.widgetKey)?.title || w.widgetKey;
  }

  categoryOf(w: DraftWidget): string {
    const category = this.byKey().get(w.widgetKey)?.category as WidgetCategoryName | undefined;
    return category ? CATEGORY_LABEL[category] : '';
  }

  permissionOf(w: DraftWidget): string | null {
    return this.byKey().get(w.widgetKey)?.requiredPermission ?? null;
  }

  audienceSummary(w: DraftWidget): string {
    if (w.audience.length === 0) return '';
    return 'Only for ' + w.audience.map(t => t.name).join(', ');
  }

  narrowingSummary(w: DraftWidget, names: ReadonlyMap<string, string>): string {
    const shown = w.workspaceIds.map(id => names.get(id.toLowerCase()) ?? 'a workspace');
    const hidden = w.hiddenWorkspaceCount ? `${w.hiddenWorkspaceCount} you cannot see` : '';
    const all = [...shown, hidden].filter(Boolean);
    return all.length ? 'Only ' + all.join(', ') : '';
  }

  /**
   * WO-2026-15 DB-2: a strategy widget limited to workspaces shows the plans linked to them (within each viewer's
   * strategic scope) — said on the widget, as the preview draws it.
   */
  strategyNote(w: DraftWidget): string {
    if (this.byKey().get(w.widgetKey)?.category !== 'strategy') return '';
    // A widget's own workspaces narrow within the dashboard's, so they are the ones that count when set.
    if (w.workspaceIds.length > 0 || w.hiddenWorkspaceCount > 0) return "Shows the strategies linked to this widget's workspaces";
    const d = this.draft();
    if (d.workspaceIds.length > 0 || d.hiddenWorkspaceCount > 0) return "Shows the strategies linked to this dashboard's workspaces";
    return '';
  }

  /** Workspace titles by id, for the summaries (given by the builder). */
  readonly workspaceNames = input<ReadonlyMap<string, string>>(new Map());

  // ── Changes ──────────────────────────────────────────────

  add(item: WidgetCatalogItem, at?: number): void {
    if (!this.editable() || this.full()) return;
    const widget = newWidget(item);
    const widgets = [...this.draft().widgets];
    const index = at === undefined ? widgets.length : Math.max(0, Math.min(at, widgets.length));
    widgets.splice(index, 0, widget);
    this.draft.set({ ...this.draft(), widgets });
    this.status.set(`${item.title} added as widget ${index + 1} of ${widgets.length}.`);
    this.focusLater(`[data-uid="${widget.uid}"] .le-item__title`);
  }

  move(index: number, by: -1 | 1): void {
    const widgets = this.draft().widgets;
    const to = index + by;
    if (!this.editable() || to < 0 || to >= widgets.length) return;
    this.draft.set({ ...this.draft(), widgets: moved(widgets, index, to) });
    this.status.set(`${this.titleOf(widgets[index])} moved to position ${to + 1} of ${widgets.length}.`);
    this.focusLater(`[data-uid="${widgets[index].uid}"] [data-move="${by}"]`, `[data-uid="${widgets[index].uid}"] .le-item__title`);
  }

  setSpan(index: number, colSpan: number): void {
    if (!this.editable()) return;
    const widgets = this.draft().widgets.map((w, i) => i === index ? { ...w, colSpan } : w);
    this.draft.set({ ...this.draft(), widgets });
    this.status.set(`${this.titleOf(widgets[index])}: ${spanLabel(colSpan).toLowerCase()}.`);
  }

  remove(index: number): void {
    if (!this.editable()) return;
    const widgets = this.draft().widgets;
    const gone = widgets[index];
    this.draft.set({ ...this.draft(), widgets: widgets.filter((_, i) => i !== index) });
    this.status.set(`${this.titleOf(gone)} removed.`);
    const next = widgets[index + 1] ?? widgets[index - 1];
    this.focusLater(next ? `[data-uid="${next.uid}"] .le-item__title` : '.le-palette__add, .le-empty');
  }

  /** A drop in the list: a reorder, or a palette widget added where it was dropped. */
  dropped(event: CdkDragDrop<unknown>): void {
    if (!this.editable()) return;
    if (event.previousContainer === event.container) {
      if (event.previousIndex === event.currentIndex) return;
      const widgets = this.draft().widgets;
      this.draft.set({ ...this.draft(), widgets: moved(widgets, event.previousIndex, event.currentIndex) });
      this.status.set(`${this.titleOf(widgets[event.previousIndex])} moved to position ${event.currentIndex + 1}.`);
      return;
    }
    const item = event.item.data as WidgetCatalogItem;
    this.add(item, event.currentIndex);
  }

  /** WO-2026-15 DB-3: a drop in the "As drawn" rows — the drawn widgets in their new order, the others where they were. */
  droppedInRows(event: CdkDragDrop<number>): void {
    if (!this.editable()) return;
    const from = { row: event.previousContainer.data, index: event.previousIndex };
    const to = { row: event.container.data, index: event.currentIndex };
    if (from.row === to.row && from.index === to.index) return;
    const rows = this.rows().map(row => row.items.map(b => b.widget));
    const drawn = movedInRows(rows, from, to);
    const widgets = withSubsetOrder(this.draft().widgets, isDrawn, drawn);
    this.draft.set({ ...this.draft(), widgets });
    const moved = widgets.findIndex(w => w.uid === event.item.data);
    if (moved >= 0) this.status.set(movedSentence(this.titleOf(widgets[moved]), moved + 1, widgets.length));
  }

  /** The palette is a source only: nothing is dropped back into it. */
  readonly noEnter = () => false;

  settings(widget: DraftWidget, trigger: EventTarget | null): void {
    this.openSettings.emit({ uid: widget.uid, trigger: trigger as HTMLElement | null });
  }

  private focusLater(...selectors: string[]): void {
    afterNextRender(() => {
      for (const selector of selectors) {
        const el = this.host.nativeElement.querySelector<HTMLElement>(selector);
        if (el && !el.matches(':disabled')) { el.focus(); return; }
      }
    }, { injector: this.injector });
  }
}
