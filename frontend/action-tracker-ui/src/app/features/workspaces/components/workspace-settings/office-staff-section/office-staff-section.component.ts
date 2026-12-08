import {
  ChangeDetectionStrategy, Component, Injector, afterNextRender, computed, effect, inject, input, signal, untracked,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { WorkspaceOfficeStaff } from '../../../../../models/workspace-office.model';
import { WorkspaceOfficeService } from '../../../../../services/workspace-office.service';
import { HasPermissionDirective } from '../../../../../shared';
import { showErrorHere } from '../../../../../core/http/server-reason';

/** An admin or member of the workspace, as the settings page lists them. */
export interface OfficePerson {
  userId: string;
  userName: string;
  email?: string | null;
}

/**
 * Workspace Settings → "Office staff" (WO-2026-12 F-6, owner decision of 2026-12-08): people whose created action
 * items count as this office's office actions, like those of a VP-role holder — while they are an admin or member of
 * the workspace (the server reads that at each request; `counts` on each row). Everyone who opens the page sees the
 * list; this workspace's admins and the Admin role (`canManage`) with `Workspaces.Edit` add one of the workspace's
 * admins or members and remove people. The list is read again when the page's admins or members change, so
 * `counts` stays true. The server's reason for a refused change is shown in the section.
 */
@Component({
  selector: 'app-office-staff-section',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [HasPermissionDirective, DatePipe],
  templateUrl: './office-staff-section.component.html',
  styleUrl: './office-staff-section.component.scss',
})
export class OfficeStaffSectionComponent {
  private readonly service = inject(WorkspaceOfficeService);
  private readonly injector = inject(Injector);

  readonly workspaceId = input.required<string>();
  /** This workspace's admins or an Admin (`canManageSettings`); `Workspaces.Edit` on top. */
  readonly canManage = input(false);
  /** The workspace's admins and members, as the page holds them. */
  readonly admins = input<readonly OfficePerson[]>([]);
  readonly members = input<readonly OfficePerson[]>([]);

  readonly items = signal<WorkspaceOfficeStaff[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal<string | null>(null);
  readonly actionError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly selected = signal('');
  readonly announcement = signal('');

  /** Admins and members, each once, by name. */
  readonly people = computed(() => {
    const byId = new Map<string, OfficePerson>();
    for (const p of [...this.admins(), ...this.members()]) if (!byId.has(p.userId)) byId.set(p.userId, p);
    return [...byId.values()].sort((a, b) => a.userName.localeCompare(b.userName));
  });

  /** Who can still be added: admins and members not on the list. */
  readonly candidates = computed(() => {
    const listed = new Set(this.items().map(i => i.userId));
    return this.people().filter(p => !listed.has(p.userId));
  });

  readonly countingCount = computed(() => this.items().filter(i => i.counts).length);

  private readonly loadOnWorkspace = effect(() => {
    const id = this.workspaceId();
    untracked(() => this.load(id));
  });

  /** A change to the page's admins or members can change `counts`: read the list again (not on the first run). */
  private peopleKey: string | null = null;
  private readonly reloadOnPeople = effect(() => {
    const key = this.people().map(p => p.userId).sort().join('|');
    untracked(() => {
      if (this.peopleKey !== null && this.peopleKey !== key && !this.loading()) this.refresh();
      this.peopleKey = key;
    });
  });

  private load(workspaceId: string): void {
    this.loading.set(true);
    this.loadError.set(null);
    this.service.getOfficeStaff(workspaceId).subscribe({
      next: res => {
        this.items.set(res.data ?? []);
        this.loading.set(false);
      },
      error: (err: HttpErrorResponse) => {
        this.loadError.set(showErrorHere(err) ?? 'The office staff list could not be loaded.');
        this.loading.set(false);
      },
    });
  }

  /** Re-reads the list without the loading state, so focus survives. */
  private refresh(after?: () => void): void {
    this.service.getOfficeStaff(this.workspaceId()).subscribe({
      next: res => {
        this.items.set(res.data ?? []);
        after?.();
      },
      error: () => after?.(),
    });
  }

  statusText(s: WorkspaceOfficeStaff): string {
    if (s.counts) return 'Counts';
    return s.isAdminOrMember ? 'Not counted' : 'Not counted: no longer an admin or member';
  }

  add(event?: Event): void {
    event?.preventDefault();
    if (this.busy()) return;
    const userId = this.selected();
    if (!userId) {
      this.actionError.set('Choose a person.');
      this.focus('osPerson');
      return;
    }
    const person = this.people().find(p => p.userId === userId);
    this.busy.set(true);
    this.actionError.set(null);
    this.service.addOfficeStaff(this.workspaceId(), userId).subscribe({
      next: () => {
        this.busy.set(false);
        this.selected.set('');
        this.announce(`Added ${person?.userName ?? 'the person'} to the office staff.`);
        this.refresh(() => this.focus('osPerson', 'osHeading'));
      },
      error: (err: HttpErrorResponse) => {
        this.busy.set(false);
        this.actionError.set(showErrorHere(err) ?? 'The person could not be added.');
        // A 409 means someone else added them meanwhile: show the current list.
        this.refresh(() => this.focus('osPerson', 'osHeading'));
      },
    });
  }

  remove(s: WorkspaceOfficeStaff): void {
    if (this.busy()) return;
    const index = this.items().findIndex(i => i.userId === s.userId);
    this.busy.set(true);
    this.actionError.set(null);
    this.service.removeOfficeStaff(this.workspaceId(), s.userId).subscribe({
      next: () => {
        this.busy.set(false);
        this.announce(`Removed ${s.fullName} from the office staff.`);
        this.refresh(() => {
          const next = this.items()[Math.min(index, this.items().length - 1)];
          this.focus(next ? `osRemove-${next.userId}` : 'osPerson', 'osHeading');
        });
      },
      error: (err: HttpErrorResponse) => {
        this.busy.set(false);
        this.actionError.set(showErrorHere(err) ?? 'The person could not be removed.');
        this.refresh(() => this.focus(`osRemove-${s.userId}`, 'osHeading'));
      },
    });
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
