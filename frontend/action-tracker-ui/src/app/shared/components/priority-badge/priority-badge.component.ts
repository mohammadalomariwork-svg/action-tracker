import { Component, input, computed } from '@angular/core';
import { ActionPriority } from '../../../core/models/action-item.model';
import { toActionPriority } from '../../utils/action-enum.util';

interface BadgeConfig { label: string; cssClass: string; }

const PRIORITY_CONFIG: Record<ActionPriority, BadgeConfig> = {
  [ActionPriority.Critical]: { label: 'Critical', cssClass: 'badge--red'    },
  [ActionPriority.High]:     { label: 'High',     cssClass: 'badge--orange' },
  [ActionPriority.Medium]:   { label: 'Medium',   cssClass: 'badge--yellow' },
  [ActionPriority.Low]:      { label: 'Low',      cssClass: 'badge--green'  },
};

const UNKNOWN: BadgeConfig = { label: 'Unknown', cssClass: 'badge--gray' };

/**
 * An action item's priority. Pass what the API sends: `priority` (a camelCase string such
 * as `"high"`) and `priorityCode` as `code` — the code wins (`toActionPriority`).
 */
@Component({
  selector: 'app-priority-badge',
  standalone: true,
  templateUrl: './priority-badge.component.html',
  styleUrl: './priority-badge.component.scss',
})
export class PriorityBadgeComponent {
  readonly priority = input.required<ActionPriority | string | number | null | undefined>();
  readonly code = input<number | null | undefined>(undefined);

  readonly config = computed(() => {
    const p = toActionPriority(this.priority(), this.code());
    return p === null ? UNKNOWN : PRIORITY_CONFIG[p];
  });
}
