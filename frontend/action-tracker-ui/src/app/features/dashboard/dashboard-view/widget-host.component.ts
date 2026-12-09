import {
  ChangeDetectionStrategy, Component, OnInit, ViewChild, ViewContainerRef, computed, inject, input, inputBinding, output, outputBinding,
} from '@angular/core';

import { DashboardViewWidget, WidgetRef, WidgetState } from '../../../models/dashboard-widget.model';
import { DashPanelComponent, PANEL_NOTE, PANEL_TITLE } from '../shared/dash-panel.component';
import { WidgetDrill } from '../shared/drilldown.model';
import { widgetRegistration } from '../widgets/widget-registry';
import { workspaceRelationNote } from '../widgets/workspace-relation';

/**
 * One stored widget (WO-2026-11 D-3): creates the component registered for its key and
 * passes it the state, settings and ref. An administrator's title replaces the panel's own;
 * a stat row, which has none, gets it as a heading. A key without a component (the D-5
 * staff widgets) shows the server's note.
 *
 * WO-2026-15 DB-1: while the page has a workspace filter, a widget that does not follow it fully says so — in its
 * panel's header, or above a stat row.
 */
@Component({
  selector: 'app-widget-host',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent],
  providers: [
    { provide: PANEL_TITLE, useFactory: () => inject(WidgetHostComponent).customTitle },
    { provide: PANEL_NOTE, useFactory: () => inject(WidgetHostComponent).relationNote },
  ],
  template: `
    @if (headed()) {
      @if (customTitle()) {
        <h2 class="wh__title">{{ customTitle() }}</h2>
      }
      @if (relationNote(); as n) {
        <p class="wh__note"><i class="bi bi-funnel" aria-hidden="true"></i> {{ n }}</p>
      }
    }
    <ng-container #slot />
    @if (!registration()) {
      <app-dash-panel [title]="widget().title">
        <p class="panel-empty">{{ note() || 'This widget has no data yet.' }}</p>
      </app-dash-panel>
    }
  `,
  styleUrl: './widget-host.component.scss',
  host: { '[class.wh--titled]': 'headed()' },
})
export class WidgetHostComponent implements OnInit {
  readonly widget      = input.required<DashboardViewWidget>();
  readonly dashboardId = input.required<string>();
  readonly state       = input.required<WidgetState<unknown>>();
  /** Why the widget has no data (WidgetData.note). */
  readonly note        = input<string | null>(null);
  /** The page has a workspace filter (WO-2026-15 DB-1): say how this widget relates to it. */
  readonly workspaceFilterShown = input(false);

  readonly drill = output<WidgetDrill>();
  readonly retry = output<void>();

  readonly registration = computed(() => widgetRegistration(this.widget().widgetKey));
  readonly customTitle  = computed(() => this.widget().customTitle || null);
  readonly relationNote = computed(() => this.workspaceFilterShown() ? workspaceRelationNote(this.widget().workspaceFilter) : null);
  /** A stat row has no panel: its title and its note go above it. */
  readonly headed       = computed(() => !!this.registration()?.statRow && (!!this.customTitle() || !!this.relationNote()));
  private readonly ref  = computed<WidgetRef>(() => ({ dashboardId: this.dashboardId(), widgetId: this.widget().id }));

  @ViewChild('slot', { static: true, read: ViewContainerRef }) private slot!: ViewContainerRef;

  ngOnInit(): void {
    const registration = this.registration();
    if (!registration) return;
    this.slot.createComponent(registration.component, {
      bindings: [
        inputBinding('state', this.state),
        inputBinding('settings', () => this.widget().settings),
        inputBinding('widgetRef', this.ref),
        outputBinding<WidgetDrill>('drill', request => this.drill.emit(request)),
        outputBinding<void>('retry', () => this.retry.emit()),
      ],
    });
  }
}
