import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';

import { DashboardViewWidget, WidgetState } from '../../../models/dashboard-widget.model';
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

/**
 * The widgets of a dashboard laid out in rows (WO-2026-11 D-3, moved out of `DashboardViewComponent` in D-4 so the
 * Dashboards Management preview draws a dashboard exactly as its page does). Rows come from `dashboardRows`;
 * a group of panels with nothing at all to show gives way to one message (`widget-empty.ts`). The host is
 * `display: contents`, so each row is an item of the page's column, as before.
 */
@Component({
  selector: 'app-dashboard-body',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, WidgetHostComponent],
  template: `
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

  readonly drill = output<WidgetDrill>();
  readonly retry = output<DashboardViewWidget>();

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

  stateOf(widget: DashboardViewWidget): WidgetState<unknown> {
    return this.states().get(widget.id) ?? LOADING;
  }

  noteOf(widget: DashboardViewWidget): string | null {
    return this.notes().get(widget.id) ?? null;
  }
}
