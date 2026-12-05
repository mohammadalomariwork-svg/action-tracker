import { Component, input, computed } from '@angular/core';
import { ActionStatus } from '../../../core/models/action-item.model';
import { ACTION_STATUS_LABELS, toActionStatus } from '../../utils/action-enum.util';

interface BadgeConfig { label: string; cssClass: string; }

const STATUS_CLASS: Record<ActionStatus, string> = {
  [ActionStatus.ToDo]:       'badge--gray',
  [ActionStatus.InProgress]: 'badge--blue',
  [ActionStatus.InReview]:   'badge--purple',
  [ActionStatus.Done]:       'badge--green',
  [ActionStatus.Overdue]:    'badge--red',
  [ActionStatus.Deferred]:   'badge--amber',
  [ActionStatus.Cancelled]:  'badge--muted',
};

const UNKNOWN: BadgeConfig = { label: 'Unknown', cssClass: 'badge--gray' };

/**
 * An action item's status. Pass what the API sends: `status` (a camelCase string such as
 * `"inProgress"`, or the PascalCase name from `/management`'s recent activity) and, where
 * the response has it, `statusCode` as `code` — the code wins (`toActionStatus`).
 */
@Component({
  selector: 'app-status-badge',
  standalone: true,
  templateUrl: './status-badge.component.html',
  styleUrl: './status-badge.component.scss',
})
export class StatusBadgeComponent {
  readonly status = input.required<ActionStatus | string | number | null | undefined>();
  readonly code = input<number | null | undefined>(undefined);

  readonly config = computed<BadgeConfig>(() => {
    const s = toActionStatus(this.status(), this.code());
    return s === null ? UNKNOWN : { label: ACTION_STATUS_LABELS[s], cssClass: STATUS_CLASS[s] };
  });
}
