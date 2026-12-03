import { Component, input, computed } from '@angular/core';
import { ActionStatus } from '../../../core/models/action-item.model';
import { toActionStatus } from '../../utils/action-enum.util';

interface BadgeConfig { label: string; cssClass: string; }

const STATUS_CONFIG: Record<ActionStatus, BadgeConfig> = {
  [ActionStatus.ToDo]:      { label: 'To Do',       cssClass: 'badge--gray'   },
  [ActionStatus.InProgress]:{ label: 'In Progress',  cssClass: 'badge--blue'   },
  [ActionStatus.InReview]:  { label: 'In Review',    cssClass: 'badge--purple' },
  [ActionStatus.Done]:      { label: 'Done',         cssClass: 'badge--green'  },
  [ActionStatus.Overdue]:   { label: 'Overdue',      cssClass: 'badge--red'    },
  [ActionStatus.Deferred]:  { label: 'Deferred',     cssClass: 'badge--amber'  },
  [ActionStatus.Cancelled]: { label: 'Cancelled',    cssClass: 'badge--muted'  },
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

  readonly config = computed(() => {
    const s = toActionStatus(this.status(), this.code());
    return s === null ? UNKNOWN : STATUS_CONFIG[s];
  });
}
