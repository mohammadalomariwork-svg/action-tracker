import { Injectable, Signal, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';

import { DashboardView } from '../../../models/dashboard-widget.model';
import { DashboardDrill, DashboardDrillTarget } from '../shared/drilldown.model';
import { AddressChange, DashboardAddress, addressParams, drillDestination, drillTarget } from './dashboard-address';

/** What the page tells the navigator: the dashboard open, the viewer's dashboards and the address it uses. */
export interface NavigatorPage {
  dashboard: Signal<DashboardView | null>;
  tabs: Signal<readonly DashboardView[]>;
  values: Signal<DashboardAddress>;
}

/**
 * Drill between dashboards (WO-2026-12 F-8), provided by the dashboard page: a widget emits a `DashboardDrill` (or
 * injects this and calls {@link open}); department, project, tracker and roadmap go where the dashboard's drill
 * targets say, with the fall-backs of `drillDestination`. A target the viewer does not have is never named to the page
 * (the server leaves it out), so it falls back the same way.
 */
@Injectable()
export class DashboardNavigator {
  private readonly router = inject(Router);
  private readonly page = signal<NavigatorPage | null>(null);

  attach(page: NavigatorPage): void {
    this.page.set(page);
  }

  /** The dashboard "Open tracker" / "Open roadmap" leads to; null = none (the button is not shown). */
  readonly tracker = computed(() => this.targetOf('tracker'));
  readonly roadmap = computed(() => this.targetOf('roadmap'));

  canOpen(target: DashboardDrillTarget): boolean {
    return target === 'department' || target === 'project' || !!this.targetOf(target);
  }

  open(drill: DashboardDrill): void {
    const page = this.page();
    const dashboard = page?.dashboard();
    if (!page || !dashboard) return;
    const destination = drillDestination(drill, dashboard, page.tabs(), page.values());
    if (destination.kind === 'page') this.router.navigate(destination.commands);
    else if (destination.kind === 'dashboard') this.go(destination.dashboardId, destination.change);
  }

  /** Writes an address: the same dashboard filtered (a history entry only for department and project), or another one. */
  go(dashboardId: string, change: AddressChange): void {
    this.router.navigate(['/dashboard', dashboardId], {
      queryParams: addressParams(change.values),
      replaceUrl: !change.push,
    });
  }

  private targetOf(target: DashboardDrillTarget): DashboardView | null {
    const page = this.page();
    const dashboard = page?.dashboard();
    if (!page || !dashboard) return null;
    const found = drillTarget(dashboard, page.tabs(), target);
    return found && found.id !== dashboard.id ? found : null;
  }
}
