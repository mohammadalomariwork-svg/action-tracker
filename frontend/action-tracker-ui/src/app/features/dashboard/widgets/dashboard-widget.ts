import { Directive, NgZone, computed, inject, input, output } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';

import { ThemeService } from '../../../services/theme.service';
import {
  WidgetKey, WidgetRef, WidgetSettingValues, WidgetState,
} from '../../../models/dashboard-widget.model';
import { WidgetDrill } from '../shared/drilldown.model';
import { settingValue } from './widget-catalog';
import { isWidgetEmpty } from './widget-empty';

/**
 * Base of every dashboard widget (WO-2026-11 D-2). A widget draws one catalogue key
 * from a {@link WidgetState} and its settings, and emits a drill (WidgetDrill: the drawer, or since F-8 another dashboard) when a
 * figure, segment or row is selected; the page hosts the drill-down drawer.
 *
 * - The data never comes from the widget itself: DashboardViewComponent loads a whole
 *   dashboard with one request and passes each widget its part.
 * - `widgetRef` names the stored widget: action drill-downs carry it and the drawer
 *   lists them through the widget's scoped route.
 * - Chart.js calls its callbacks outside Angular's zone: chart widgets wrap them in
 *   {@link inZone}. Chart widgets provide `provideCharts(withDefaultRegisterables())`
 *   themselves and draw their canvas in a fixed-height box.
 */
@Directive()
export abstract class DashboardWidget<T> {
  /** The catalogue key this widget draws. */
  abstract readonly key: WidgetKey;

  /** The data and whether it is loading or failed. */
  readonly state     = input.required<WidgetState<T>>();
  /** Stored settings; a missing or invalid one takes its catalogue default. */
  readonly settings  = input<WidgetSettingValues>({});
  /** The stored widget this one is. */
  readonly widgetRef = input<WidgetRef | null>(null);

  readonly drill = output<WidgetDrill>();
  /** "Try again" after a failure — the host reloads the data. */
  readonly retry = output<void>();

  readonly data    = computed(() => this.state().data);
  readonly loading = computed(() => this.state().loading);
  readonly failed  = computed(() => this.state().failed);
  /** Nothing to draw: loading, failed, or loaded without anything in it (`WidgetStatusComponent` words it). */
  readonly blank   = computed(() => this.loading() || this.failed() || isWidgetEmpty(this.key, this.data()));

  private readonly zone = inject(NgZone);
  /** Read by chart options so the colours resolved from CSS variables refresh on a theme change. */
  protected readonly theme = toSignal(inject(ThemeService).currentTheme$, { initialValue: 'dark' as const });

  /** A setting of this widget's catalogue schema (stored value, else the default). */
  protected setting(name: string): number {
    return settingValue(this.key, this.settings(), name);
  }

  /** A headline figure: a dash once loading failed (it would be wrong, not zero), else the value or 0. */
  protected figure(value: number | string | null | undefined): number | string {
    return this.failed() ? '—' : (value ?? 0);
  }

  /** Chart.js fires callbacks outside Angular's zone. */
  protected inZone(fn: () => void): void {
    this.zone.run(fn);
  }

  /**
   * Opens a drill-down. A stored widget's levels go through its scoped routes: its action lists
   * and (WO-2026-11 D-5) the deeper levels its rows open.
   */
  protected open(request: WidgetDrill): void {
    const ref = this.widgetRef();
    this.drill.emit(ref ? { ...request, widget: ref } : request);
  }
}
