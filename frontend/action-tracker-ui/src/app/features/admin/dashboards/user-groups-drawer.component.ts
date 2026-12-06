import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, OnInit, afterNextRender, computed, inject, output, signal, viewChild,
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { toSignal } from '@angular/core/rxjs-interop';
import { Observable } from 'rxjs';

import { showErrorHere } from '../../../core/http/server-reason';
import { UserGroupDetail, UserGroupSummary } from '../../../models/dashboard-admin.model';
import { PersonOption } from '../../../models/project-people.model';
import { UserGroupService } from '../../../services/dashboard-admin.service';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PersonPickerComponent } from '../../../shared/components/person-picker/person-picker.component';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { BuilderLookups, LOOKUP_NOTES } from './builder-lookups';
import { MAX_NAME, cleanText } from './dashboard-draft';

const MAX_GROUP_DESCRIPTION = 500;

/**
 * "Manage groups" (WO-2026-11 D-4, Q1): user groups — named lists of users — and their members, over
 * `/api/admin/user-groups`. Unlike the builder, **each action saves at once**: a group belongs to every dashboard
 * and widget that names it. Create needs DashboardManagement.Create, rename / members / restore Edit, delete
 * Delete; adding members also needs UserManagement.View (the user search). Refusals show in the drawer.
 */
@Component({
  selector: 'app-user-groups-drawer',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ConfirmDialogComponent, PersonPickerComponent],
  templateUrl: './user-groups-drawer.component.html',
  styleUrl: './user-groups-drawer.component.scss',
  host: { '(keydown)': 'onKeydown($event)' },
})
export class UserGroupsDrawerComponent implements OnInit {
  private readonly api = inject(UserGroupService);
  private readonly injector = inject(Injector);
  private readonly permissionState = inject(PermissionStateService);
  readonly lookups = inject(BuilderLookups);

  /** After any change (the builder reloads its group list). */
  readonly changed = output<void>();
  readonly closed  = output<void>();

  private readonly panel   = viewChild.required<ElementRef<HTMLElement>>('panel');
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');
  private readonly confirm = viewChild.required<ConfirmDialogComponent>('confirmDialog');

  private readonly perms = toSignal(this.permissionState.permissions$, { initialValue: [] });
  readonly can = computed(() => {
    this.perms();
    const has = (a: string) => this.permissionState.hasPermission('DashboardManagement', a);
    return { create: has('Create'), edit: has('Edit'), delete: has('Delete') };
  });

  readonly groups      = signal<UserGroupSummary[] | null>(null);
  readonly showDeleted = signal(false);
  readonly error       = signal<string | null>(null);
  readonly status      = signal('');
  readonly busy        = signal(false);

  readonly newName = signal('');
  readonly newDescription = signal('');
  readonly newTried = signal(false);
  readonly newNameProblem = computed(() => groupNameProblem(this.newName()));

  /** The group whose members are open. */
  readonly open = signal<UserGroupDetail | null>(null);
  readonly toAdd = signal<PersonOption[]>([]);
  readonly openMemberIds = computed(() => (this.open()?.members ?? []).map(m => m.userId));
  readonly renaming = signal<{ id: string; name: string; description: string } | null>(null);
  readonly pendingDelete = signal<UserGroupSummary | null>(null);
  private confirmTrigger: HTMLElement | null = null;

  readonly usersNote = LOOKUP_NOTES.users;
  readonly maxName = MAX_NAME;
  readonly maxDescription = MAX_GROUP_DESCRIPTION;

  ngOnInit(): void {
    this.load();
    afterNextRender(() => this.heading().nativeElement.focus(), { injector: this.injector });
  }

  load(): void {
    this.api.list(this.showDeleted()).subscribe({
      next: list => this.groups.set(list),
      error: err => this.fail(err, 'The groups could not be loaded.'),
    });
  }

  toggleDeleted(on: boolean): void {
    this.showDeleted.set(on);
    this.load();
  }

  create(): void {
    this.newTried.set(true);
    if (this.newNameProblem()) return;
    this.run(this.api.create(cleanText(this.newName()), this.newDescription().trim() || null), detail => {
      this.newName.set('');
      this.newDescription.set('');
      this.newTried.set(false);
      this.say(`Group ${detail.name} created.`);
      this.open.set(detail);
    });
  }

  startRename(g: UserGroupSummary): void {
    this.renaming.set({ id: g.id, name: g.name, description: g.description ?? '' });
    afterNextRender(() => this.panel().nativeElement.querySelector<HTMLInputElement>('#ugd-rename-name')?.focus(), { injector: this.injector });
  }

  saveRename(): void {
    const r = this.renaming();
    if (!r || groupNameProblem(r.name)) return;
    this.run(this.api.update(r.id, cleanText(r.name), r.description.trim() || null), detail => {
      this.renaming.set(null);
      this.say(`Group renamed to ${detail.name}.`);
      if (this.open()?.id === detail.id) this.open.set(detail);
    });
  }

  openMembers(g: UserGroupSummary): void {
    if (this.open()?.id === g.id) { this.open.set(null); return; }
    this.api.get(g.id).subscribe({
      next: detail => { this.open.set(detail); this.toAdd.set([]); },
      error: err => this.fail(err, 'The members could not be loaded.'),
    });
  }

  addMembers(): void {
    const g = this.open();
    const ids = this.toAdd().map(p => p.userId);
    if (!g || !ids.length) return;
    this.run(this.api.addMembers(g.id, ids), detail => {
      this.open.set(detail);
      this.toAdd.set([]);
      this.say(`${ids.length} member${ids.length === 1 ? '' : 's'} added to ${detail.name}.`);
    });
  }

  removeMember(userId: string, name: string): void {
    const g = this.open();
    if (!g) return;
    this.run(this.api.removeMember(g.id, userId), detail => {
      this.open.set(detail);
      this.say(`${name} removed from ${detail.name}.`);
    });
  }

  askDelete(g: UserGroupSummary, trigger: EventTarget | null): void {
    this.pendingDelete.set(g);
    this.confirmTrigger = trigger as HTMLElement | null;
    this.confirm().open();
  }

  confirmed(yes: boolean): void {
    const g = this.pendingDelete();
    this.pendingDelete.set(null);
    if (!yes || !g) { this.confirmTrigger?.focus(); return; }
    this.busy.set(true);
    this.api.delete(g.id).subscribe({
      next: () => {
        this.busy.set(false);
        if (this.open()?.id === g.id) this.open.set(null);
        this.say(`Group ${g.name} deleted. Dashboards and widgets that name it now match nobody until it is restored.`);
        this.after();
        afterNextRender(() => this.heading().nativeElement.focus(), { injector: this.injector });
      },
      error: err => { this.busy.set(false); this.fail(err, 'The group could not be deleted.'); },
    });
  }

  restore(g: UserGroupSummary): void {
    this.run(this.api.restore(g.id), detail => this.say(`Group ${detail.name} restored.`));
  }

  close(): void {
    this.closed.emit();
  }

  private run(call: Observable<UserGroupDetail>, done: (detail: UserGroupDetail) => void): void {
    this.busy.set(true);
    this.error.set(null);
    call.subscribe({
      next: detail => { this.busy.set(false); done(detail); this.after(); },
      error: err => { this.busy.set(false); this.fail(err, 'The change could not be saved.'); },
    });
  }

  private after(): void {
    this.load();
    this.changed.emit();
  }

  private say(text: string): void {
    this.error.set(null);
    this.status.set(text);
  }

  private fail(err: HttpErrorResponse, fallback: string): void {
    this.error.set(showErrorHere(err) ?? fallback);
  }

  onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Escape' && !event.defaultPrevented && !document.querySelector('.modal.show')) {
      event.preventDefault();
      this.close();
      return;
    }
    if (event.key !== 'Tab') return;
    const focusable = [...this.panel().nativeElement.querySelectorAll<HTMLElement>(
      'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])')]
      .filter(el => el.offsetParent !== null);
    if (!focusable.length) return;
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
    else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
  }
}

/** The server's group name rule (DashboardNameRules.NameProblem with "group"). */
export function groupNameProblem(raw: string): string | null {
  const name = cleanText(raw);
  if (!name) return 'Enter a name for the group.';
  // eslint-disable-next-line no-control-regex
  if (/[\u0000-\u001F\u007F-\u009F]/.test(name)) return 'The group name contains a character that is not allowed.';
  if (name.length > MAX_NAME) return `The group name can be at most ${MAX_NAME} characters.`;
  return null;
}
