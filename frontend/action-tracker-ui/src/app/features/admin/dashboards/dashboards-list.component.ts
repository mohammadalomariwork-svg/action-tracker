import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild,
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';

import { showErrorHere } from '../../../core/http/server-reason';
import { ToastService } from '../../../core/services/toast.service';
import { DashboardSummary } from '../../../models/dashboard-admin.model';
import { DashboardAdminService } from '../../../services/dashboard-admin.service';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { AdminBreadcrumbComponent } from '../components/shared/admin-breadcrumb/admin-breadcrumb.component';
import { MAX_DESCRIPTION, MAX_NAME, assignedSummary, cleanText, descriptionProblem, nameProblem } from './dashboard-draft';

/**
 * Admin Panel → Dashboards Management (`/admin/dashboards`, WO-2026-11 D-4). Every dashboard with its system badge,
 * active switch, who it is assigned to, its workspaces and widget count. Each action shows only to a holder of the
 * permission its route checks: open (View), new and clone (Create), the active switch and restore (Edit), delete
 * (Delete); system dashboards cannot be switched off or deleted (the reason is shown). Each list action is one
 * request and saves at once. "New dashboard" creates it empty and unassigned, then opens the builder.
 */
@Component({
  selector: 'app-dashboards-list',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, AdminBreadcrumbComponent, PageHeaderComponent, ConfirmDialogComponent],
  templateUrl: './dashboards-list.component.html',
  styleUrl: './dashboards-list.component.scss',
  host: { '(keydown.escape)': 'closeNew()' },
})
export class DashboardsListComponent {
  private readonly api = inject(DashboardAdminService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly permissionState = inject(PermissionStateService);

  private readonly confirm = viewChild.required<ConfirmDialogComponent>('confirmDialog');

  private readonly perms = toSignal(this.permissionState.permissions$, { initialValue: [] });
  readonly can = computed(() => {
    this.perms();
    const has = (a: string) => this.permissionState.hasPermission('DashboardManagement', a);
    return { create: has('Create'), edit: has('Edit'), delete: has('Delete') };
  });

  readonly dashboards  = signal<DashboardSummary[] | null>(null);
  readonly loadError   = signal<string | null>(null);
  readonly showDeleted = signal(false);
  readonly busyId      = signal<string | null>(null);
  readonly actionError = signal<string | null>(null);
  readonly status      = signal('');

  readonly live    = computed(() => (this.dashboards() ?? []).filter(d => !d.isDeleted));
  readonly deleted = computed(() => (this.dashboards() ?? []).filter(d => d.isDeleted));

  readonly assignedSummary = assignedSummary;
  readonly systemNote = 'A system dashboard cannot be switched off or deleted.';

  // ── New dashboard ───────────────────────────────────────
  readonly newOpen = signal(false);
  readonly newName = signal('');
  readonly newDescription = signal('');
  readonly newTried = signal(false);
  readonly newError = signal<string | null>(null);
  readonly creating = signal(false);
  readonly newNameProblem = computed(() => nameProblem(this.newName()));
  readonly newDescriptionProblem = computed(() => descriptionProblem(this.newDescription()));
  readonly maxName = MAX_NAME;
  readonly maxDescription = MAX_DESCRIPTION;
  private newTrigger: HTMLElement | null = null;

  private pendingDelete: DashboardSummary | null = null;
  private confirmTrigger: HTMLElement | null = null;
  readonly confirmMessage = signal('');

  constructor() {
    this.load();
  }

  load(): void {
    this.loadError.set(null);
    this.api.list(this.showDeleted()).subscribe({
      next: list => this.dashboards.set(list),
      error: err => this.loadError.set(showErrorHere(err) ?? 'The dashboards could not be loaded.'),
    });
  }

  toggleDeleted(on: boolean): void {
    this.showDeleted.set(on);
    this.load();
  }

  workspacesText(d: DashboardSummary): string {
    if (!d.workspaceCount && !d.hiddenWorkspaceCount) return 'All of each viewer\'s';
    const parts = [d.workspaceCount ? `${d.workspaceCount}` : '', d.hiddenWorkspaceCount ? `${d.hiddenWorkspaceCount} you cannot see` : ''];
    return parts.filter(Boolean).join(' + ');
  }

  // ── Actions (each saves at once) ────────────────────────
  setActive(d: DashboardSummary, isActive: boolean, input: HTMLInputElement): void {
    this.busyId.set(d.id);
    this.actionError.set(null);
    this.api.setActive(d.id, isActive).subscribe({
      next: saved => {
        this.busyId.set(null);
        this.replace(d.id, { isActive: saved.isActive, updatedAt: saved.updatedAt });
        this.status.set(`${d.name} is ${saved.isActive ? 'active' : 'switched off'}.`);
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        input.checked = d.isActive;
        this.fail(err, `${d.name} could not be switched ${isActive ? 'on' : 'off'}.`);
      },
    });
  }

  clone(d: DashboardSummary): void {
    this.busyId.set(d.id);
    this.actionError.set(null);
    this.api.clone(d.id).subscribe({
      next: copy => {
        this.busyId.set(null);
        this.toast.success(`Copied as "${copy.name}". It is assigned to nobody yet.`);
        this.router.navigate(['/admin/dashboards', copy.id]);
      },
      error: err => { this.busyId.set(null); this.fail(err, `${d.name} could not be cloned.`); },
    });
  }

  askDelete(d: DashboardSummary, trigger: EventTarget | null): void {
    this.pendingDelete = d;
    this.confirmTrigger = trigger as HTMLElement | null;
    this.confirmMessage.set(`Delete "${d.name}"? Nobody sees it any more; it can be restored with "Show deleted".`);
    this.confirm().open();
  }

  confirmed(yes: boolean): void {
    const d = this.pendingDelete;
    this.pendingDelete = null;
    if (!yes || !d) { this.confirmTrigger?.focus(); return; }
    this.busyId.set(d.id);
    this.api.delete(d.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.status.set(`${d.name} deleted.`);
        this.toast.success(`"${d.name}" deleted.`);
        this.load();
        afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>('h1, #dl-new')?.focus(), { injector: this.injector });
      },
      error: err => { this.busyId.set(null); this.fail(err, `${d.name} could not be deleted.`); },
    });
  }

  restore(d: DashboardSummary): void {
    this.busyId.set(d.id);
    this.api.restore(d.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.toast.success(`"${d.name}" restored.`);
        this.load();
      },
      error: err => { this.busyId.set(null); this.fail(err, `${d.name} could not be restored.`); },
    });
  }

  // ── New dashboard ───────────────────────────────────────
  openNew(trigger: EventTarget | null): void {
    this.newTrigger = trigger as HTMLElement | null;
    this.newName.set('');
    this.newDescription.set('');
    this.newTried.set(false);
    this.newError.set(null);
    this.newOpen.set(true);
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLInputElement>('#dl-new-name')?.focus(), { injector: this.injector });
  }

  closeNew(): void {
    if (!this.newOpen() || this.creating()) return;
    this.newOpen.set(false);
    const trigger = this.newTrigger;
    afterNextRender(() => trigger?.focus(), { injector: this.injector });
  }

  create(): void {
    this.newTried.set(true);
    if (this.newNameProblem() || this.newDescriptionProblem()) return;
    this.creating.set(true);
    this.newError.set(null);
    this.api.create(cleanText(this.newName()), this.newDescription().trim() || null).subscribe({
      next: created => {
        this.creating.set(false);
        this.newOpen.set(false);
        this.router.navigate(['/admin/dashboards', created.id]);
      },
      error: err => {
        this.creating.set(false);
        this.newError.set(showErrorHere(err) ?? 'The dashboard could not be created.');
      },
    });
  }

  private replace(id: string, change: Partial<DashboardSummary>): void {
    this.dashboards.update(list => list?.map(d => d.id === id ? { ...d, ...change } : d) ?? null);
  }

  private fail(err: HttpErrorResponse, fallback: string): void {
    const reason = showErrorHere(err);
    this.actionError.set(reason ? `${fallback} ${reason}` : fallback);
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>('.dl-alert')?.focus(), { injector: this.injector });
  }
}
