import { ChangeDetectionStrategy, Component, inject } from '@angular/core';

import { HasPermissionDirective } from '../../../shared/directives/has-permission.directive';
import { NewActionLauncher } from './new-action-launcher';

/** "New Action", for people who may create action items. Draws nothing outside a dashboard. */
@Component({
  selector: 'app-new-action-button',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [HasPermissionDirective],
  template: `
    @if (launcher) {
      <button *appHasPermission="'ActionItems'; action: 'Create'" #button
              type="button" class="btn btn-primary"
              (click)="launcher.open(button)" [disabled]="launcher.opened()">
        <i class="bi bi-plus-lg" aria-hidden="true"></i>New Action
      </button>
    }
  `,
  styleUrl: './new-action-button.component.scss',
})
export class NewActionButtonComponent {
  readonly launcher = inject(NewActionLauncher, { optional: true });
}
