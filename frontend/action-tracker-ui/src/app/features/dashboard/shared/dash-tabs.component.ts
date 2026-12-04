import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

import { DashboardView } from '../../../models/dashboard-widget.model';
import { dashboardIcon } from './dashboard-icon';

/** Switcher shown at the top of every dashboard: one tab per dashboard assigned to the user (WO-2026-11 D-3). */
@Component({
  selector: 'app-dash-tabs',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <nav class="dt" aria-label="Dashboards">
      @for (tab of dashboards(); track tab.id) {
        <a class="dt__tab" [routerLink]="['/dashboard', tab.id]" [class.dt__tab--active]="tab.id === currentId()"
           [attr.aria-current]="tab.id === currentId() ? 'page' : null">
          <i [class]="icon(tab)" aria-hidden="true"></i>{{ tab.name }}
        </a>
      }
    </nav>
  `,
  styleUrl: './dash-tabs.component.scss',
})
export class DashTabsComponent {
  readonly dashboards = input.required<readonly DashboardView[]>();
  readonly currentId  = input<string | null>(null);
  readonly icon = dashboardIcon;
}
