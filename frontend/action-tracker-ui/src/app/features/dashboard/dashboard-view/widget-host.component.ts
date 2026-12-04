import {
  ChangeDetectionStrategy, Component, OnInit, ViewChild, ViewContainerRef, computed, inject, input, inputBinding, output, outputBinding,
} from '@angular/core';

import { DashboardViewWidget, WidgetRef, WidgetState } from '../../../models/dashboard-widget.model';
import { DashPanelComponent, PANEL_TITLE } from '../shared/dash-panel.component';
import { DrilldownRequest } from '../shared/drilldown.model';
import { widgetRegistration } from '../widgets/widget-registry';

/**
 * One stored widget (WO-2026-11 D-3): creates the component registered for its key and
 * passes it the state, settings and ref. An administrator's title replaces the panel's own;
 * a stat row, which has none, gets it as a heading. A key without a component (the D-5
 * staff widgets) shows the server's note.
 */
@Component({
  selector: 'app-widget-host',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent],
  providers: [{ provide: PANEL_TITLE, useFactory: () => inject(WidgetHostComponent).customTitle }],
  template: `
    @if (registration()?.statRow && customTitle()) {
      <h2 class="wh__title">{{ customTitle() }}</h2>
    }
    <ng-container #slot />
    @if (!registration()) {
      <app-dash-panel [title]="widget().title">
        <p class="panel-empty">{{ note() || 'This widget has no data yet.' }}</p>
      </app-dash-panel>
    }
  `,
  styleUrl: './widget-host.component.scss',
  host: { '[class.wh--titled]': 'registration()?.statRow && !!customTitle()' },
})
export class WidgetHostComponent implements OnInit {
  readonly widget      = input.required<DashboardViewWidget>();
  readonly dashboardId = input.required<string>();
  readonly state       = input.required<WidgetState<unknown>>();
  /** Why the widget has no data (WidgetData.note). */
  readonly note        = input<string | null>(null);

  readonly drill = output<DrilldownRequest>();
  readonly retry = output<void>();

  readonly registration = computed(() => widgetRegistration(this.widget().widgetKey));
  readonly customTitle  = computed(() => this.widget().customTitle || null);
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
        outputBinding<DrilldownRequest>('drill', request => this.drill.emit(request)),
        outputBinding<void>('retry', () => this.retry.emit()),
      ],
    });
  }
}
