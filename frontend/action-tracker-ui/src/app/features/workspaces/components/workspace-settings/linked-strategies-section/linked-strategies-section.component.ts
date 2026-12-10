import {
  ChangeDetectionStrategy, Component, Injector, afterNextRender, computed, effect, inject, input, signal, untracked,
  viewChild,
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { switchMap } from 'rxjs';

import { showErrorHere } from '../../../../../core/http/server-reason';
import { HasPermissionDirective } from '../../../../../shared';
import { ConfirmDialogComponent } from '../../../../../shared/components/confirm-dialog/confirm-dialog.component';
import {
  StrategicPlanDropdownItem, StrategicPlanStatusName, WorkspaceStrategicPlan,
} from '../../../models/workspace.model';
import { WorkspaceService } from '../../../services/workspace.service';

const STATUS_LABELS: Record<StrategicPlanStatusName, string> = {
  Draft: 'Draft',
  PendingApproval: 'Pending approval',
  Approved: 'Approved',
  Archived: 'Archived',
};

/** A plan status in words (the API sends the C# name). */
export function planStatusLabel(status: string): string {
  return STATUS_LABELS[status as StrategicPlanStatusName] ?? status;
}

/** "2026–2028", or one year. */
export function planPeriod(p: { startYear: number; endYear: number }): string {
  return p.endYear > p.startYear ? `${p.startYear}–${p.endYear}` : `${p.startYear}`;
}

/** Org unit, period and — for an active strategy — the plan's status ("Plan approved"); the badge says Archived. */
export function linkDetail(s: WorkspaceStrategicPlan): string {
  const parts = [s.orgUnitName || 'No org unit', planPeriod(s)];
  if (!s.isArchived) parts.push(`Plan ${planStatusLabel(s.status).toLowerCase()}`);
  return parts.join(' · ');
}

/** How many live projects of the workspace use the strategy's objectives, in words. */
export function projectsUsingText(count: number): string {
  if (count <= 0) return 'No project uses its objectives';
  return count === 1 ? '1 project uses its objectives' : `${count} projects use its objectives`;
}

/**
 * Workspace Settings → "Linked strategies" (WO-2026-15 ST-2; replaces "Linked Strategic Plan"): the strategic plans
 * linked to the workspace as rows — name, org unit, period, an Active or Archived badge and the projects using each
 * one. Everyone who opens the page sees the list (it comes with the workspace's response, no request of its own);
 * this workspace's admins and the Admin role (`canManage` = the server's `canManageSettings`) with `Workspaces.Edit`
 * add one from a picker that leaves out archived and already linked plans, and remove one after a confirmation.
 *
 * Every change reads the current links first and sends that list changed by the one plan (`PUT …/strategies`
 * replaces the shown links with the list sent), so a link someone else added in the meantime is not dropped. The
 * server decides: an archived plan cannot be newly linked, and a strategy whose objectives a live project of the
 * workspace uses cannot be removed (409 naming how many) — its reason is shown here, and the list is read again.
 */
@Component({
  selector: 'app-linked-strategies-section',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [HasPermissionDirective, ConfirmDialogComponent],
  templateUrl: './linked-strategies-section.component.html',
  styleUrl: './linked-strategies-section.component.scss',
})
export class LinkedStrategiesSectionComponent {
  private readonly service = inject(WorkspaceService);
  private readonly injector = inject(Injector);

  readonly workspaceId = input.required<string>();
  /** This workspace's admins or an Admin (`canManageSettings`); `Workspaces.Edit` on top. */
  readonly canManage = input(false);
  /** The links of the page's workspace response — the list first shown. */
  readonly initial = input<readonly WorkspaceStrategicPlan[] | null | undefined>(null);

  readonly items = signal<WorkspaceStrategicPlan[]>([]);
  /** `GET /workspaces/strategic-plans`; null until loaded (only for someone who can add). */
  readonly planOptions = signal<StrategicPlanDropdownItem[] | null>(null);
  readonly optionsError = signal<string | null>(null);
  readonly actionError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly selected = signal('');
  readonly announcement = signal('');
  readonly removeTarget = signal<WorkspaceStrategicPlan | null>(null);

  private readonly removeDialog = viewChild<ConfirmDialogComponent>('removeDialog');

  readonly planStatusLabel = planStatusLabel;
  readonly planPeriod = planPeriod;
  readonly projectsUsingText = projectsUsingText;
  readonly linkDetail = linkDetail;

  /** Plans that can be added: not archived, not linked already. */
  readonly candidates = computed(() => {
    const linked = new Set(this.items().map(i => i.strategicPlanId.toLowerCase()));
    return (this.planOptions() ?? []).filter(p => p.status !== 'Archived' && !linked.has(p.id.toLowerCase()));
  });

  readonly activeCount = computed(() => this.items().filter(i => !i.isArchived).length);

  readonly removeMessage = computed(() => {
    const t = this.removeTarget();
    return t
      ? `Remove "${t.name}" from this workspace? Strategic projects of this workspace can then no longer choose its objectives.`
      : '';
  });

  private readonly showInitial = effect(() => {
    const links = this.initial();
    untracked(() => this.items.set([...(links ?? [])]));
  });

  /** The picker's list, only for someone who may change the links (the add form also needs `Workspaces.Edit`). */
  private readonly loadOptions = effect(() => {
    const allowed = this.canManage();
    untracked(() => {
      if (allowed && this.planOptions() === null) this.fetchOptions();
    });
  });

  private fetchOptions(): void {
    this.optionsError.set(null);
    this.service.getStrategicPlansForDropdown().subscribe({
      next: res => this.planOptions.set(res.data ?? []),
      error: (err: HttpErrorResponse) => {
        this.planOptions.set([]);
        this.optionsError.set(showErrorHere(err) ?? 'The strategic plans could not be loaded.');
      },
    });
  }

  /** Re-reads the links without a loading state, so focus survives. */
  private refresh(after?: () => void): void {
    this.service.getStrategies(this.workspaceId()).subscribe({
      next: res => {
        this.items.set(res.data ?? []);
        after?.();
      },
      error: () => after?.(),
    });
  }

  /**
   * Reads the current links, then sends them changed by `next` — one PUT. On a refusal the server's reason is shown
   * here and the list read again.
   */
  private change(next: (current: string[]) => string[], done: () => void, failed: () => void, failText: string): void {
    this.busy.set(true);
    this.actionError.set(null);
    const workspaceId = this.workspaceId();
    this.service.getStrategies(workspaceId).pipe(
      switchMap(res => this.service.setStrategies(workspaceId, {
        strategicPlanIds: next((res.data ?? []).map(l => l.strategicPlanId)),
      })),
    ).subscribe({
      next: res => {
        this.busy.set(false);
        this.items.set(res.data ?? []);
        done();
      },
      error: (err: HttpErrorResponse) => {
        this.busy.set(false);
        this.actionError.set(showErrorHere(err) ?? failText);
        this.refresh(failed);
      },
    });
  }

  add(event?: Event): void {
    event?.preventDefault();
    if (this.busy()) return;
    const planId = this.selected();
    if (!planId) {
      this.actionError.set('Choose a strategy.');
      this.focus('lsPlan');
      return;
    }
    const plan = this.planOptions()?.find(p => p.id === planId);
    this.change(
      current => (current.some(id => id.toLowerCase() === planId.toLowerCase()) ? current : [...current, planId]),
      () => {
        this.selected.set('');
        this.announce(`Linked ${plan?.name ?? 'the strategy'} to this workspace.`);
        this.focus('lsPlan', 'lsHeading');
      },
      () => this.focus('lsPlan', 'lsHeading'),
      'The strategy could not be linked.',
    );
  }

  askRemove(link: WorkspaceStrategicPlan): void {
    if (this.busy()) return;
    this.actionError.set(null);
    this.removeTarget.set(link);
    this.removeDialog()?.open();
  }

  onRemoveConfirmed(confirmed: boolean): void {
    const target = this.removeTarget();
    this.removeTarget.set(null);
    if (!target) return;
    if (!confirmed) {
      this.focus(`lsRemove-${target.strategicPlanId}`, 'lsHeading');
      return;
    }
    const index = this.items().findIndex(i => i.strategicPlanId === target.strategicPlanId);
    const targetId = target.strategicPlanId.toLowerCase();
    this.change(
      current => current.filter(id => id.toLowerCase() !== targetId),
      () => {
        this.announce(`Removed ${target.name} from this workspace.`);
        const next = this.items()[Math.min(index, this.items().length - 1)];
        this.focus(next ? `lsRemove-${next.strategicPlanId}` : 'lsPlan', 'lsHeading');
      },
      () => this.focus(`lsRemove-${target.strategicPlanId}`, 'lsHeading'),
      'The strategy could not be removed.',
    );
  }

  private announce(text: string): void {
    this.announcement.set('');
    afterNextRender(() => this.announcement.set(text), { injector: this.injector });
  }

  private focus(id: string, fallbackId?: string): void {
    afterNextRender(() => {
      const target = document.getElementById(id) as HTMLElement | null;
      const usable = target && !(target as HTMLButtonElement).disabled ? target : null;
      (usable ?? (fallbackId ? document.getElementById(fallbackId) : null))?.focus();
    }, { injector: this.injector });
  }
}
