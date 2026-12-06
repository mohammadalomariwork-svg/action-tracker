import { ChangeDetectionStrategy, Component, computed, inject, input, model } from '@angular/core';

import { DashboardTargetTypeName } from '../../../models/dashboard-admin.model';
import { PersonOption } from '../../../models/project-people.model';
import { PersonPickerComponent } from '../../../shared/components/person-picker/person-picker.component';
import { BuilderLookups, LOOKUP_NOTES } from './builder-lookups';
import { DraftTarget } from './dashboard-draft';

/**
 * Who a dashboard (its assignments) or a widget (its audience) is for (WO-2026-11 D-4): "Everyone" (dashboards
 * only) and three pickers — roles, users, groups — built on the shared `PersonPickerComponent`. Targets that no
 * longer match anybody (a deleted role, an inactive user, a deleted group) are listed apart, named as the server
 * names them, with a Remove button: the server keeps them until they are removed. A picker whose list this
 * administrator may not read is read-only with the reason; `disabled` makes everything read-only.
 */
@Component({
  selector: 'app-target-picker',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PersonPickerComponent],
  template: `
    @if (allowEveryone()) {
      <div class="form-check form-switch tp-everyone">
        <input class="form-check-input" type="checkbox" role="switch" [id]="idPrefix() + '-everyone'"
               [checked]="hasEveryone()" [disabled]="disabled()" (change)="setEveryone($any($event.target).checked)" />
        <label class="form-check-label" [for]="idPrefix() + '-everyone'">
          Everyone <span class="tp-sub">— every active user, also people who join later</span>
        </label>
      </div>
    }
    <div class="tp-grid">
      <app-person-picker label="Roles" [inputId]="idPrefix() + '-roles'"
                         [options]="lookups.roles() ?? []" [selected]="chips('role')" (selectedChange)="set('role', $event)"
                         [disabled]="disabled() || lookups.roles() === null" [lockedNote]="note('role')"
                         choosePlaceholder="Choose a role" noneText="No roles." noneLeftText="Every role is chosen."
                         noOptionsText="No roles to choose from." />
      <app-person-picker label="Users" [inputId]="idPrefix() + '-users'"
                         [search]="lookups.searchUsers" [selected]="chips('user')" (selectedChange)="set('user', $event)"
                         [disabled]="disabled() || !lookups.searchUsers" [lockedNote]="note('user')"
                         noneText="No users." />
      <app-person-picker label="Groups" [inputId]="idPrefix() + '-groups'"
                         [options]="lookups.groups() ?? []" [selected]="chips('group')" (selectedChange)="set('group', $event)"
                         [disabled]="disabled() || lookups.groups() === null" [lockedNote]="note('group')"
                         choosePlaceholder="Choose a group" noneText="No groups." noneLeftText="Every group is chosen."
                         noOptionsText="No groups yet — create one with Manage groups." />
    </div>
    @if (unavailable().length) {
      <div class="tp-gone" role="group" [attr.aria-labelledby]="idPrefix() + '-gone'">
        <p class="tp-gone__title" [id]="idPrefix() + '-gone'">
          <i class="bi bi-exclamation-triangle" aria-hidden="true"></i> No longer match anyone
        </p>
        <ul>
          @for (t of unavailable(); track t.targetType + t.targetId) {
            <li>
              <span class="tp-gone__name">{{ kind(t.targetType) }}: {{ t.name }}</span>
              <span class="tp-gone__note">{{ t.note || 'Matches nobody now.' }}</span>
              @if (!disabled()) {
                <button type="button" class="btn btn-link btn-sm tp-gone__remove" (click)="remove(t)"
                        [attr.aria-label]="'Remove ' + kind(t.targetType).toLowerCase() + ' ' + t.name">Remove</button>
              }
            </li>
          }
        </ul>
      </div>
    }
    <p class="tp-meaning">{{ meaning() }}</p>
  `,
  styleUrl: './target-picker.component.scss',
})
export class TargetPickerComponent {
  readonly lookups = inject(BuilderLookups);

  readonly targets       = model<DraftTarget[]>([]);
  readonly allowEveryone = input(false);
  readonly disabled      = input(false);
  /** Why everything is read-only (shown under each picker). */
  readonly lockedNote    = input<string | null>(null);
  readonly idPrefix      = input('tp');
  /** What an empty list means: nobody (assignments) or everyone on the dashboard (an audience). */
  readonly emptyMeaning  = input('Nobody yet: nobody gets this dashboard.');

  readonly hasEveryone = computed(() => this.targets().some(t => t.targetType === 'everyone'));
  readonly unavailable = computed(() => this.targets().filter(t => t.targetType !== 'everyone' && !t.isAvailable));

  readonly meaning = computed(() => {
    const list = this.targets();
    if (list.length === 0) return this.emptyMeaning();
    if (this.hasEveryone()) return 'Every active user gets it; people named here also get it ranked first in their tabs.';
    return `${list.length} target${list.length === 1 ? '' : 's'} chosen.`;
  });

  private readonly chipsByType = computed(() => {
    const byType = new Map<DashboardTargetTypeName, PersonOption[]>();
    for (const t of this.targets()) {
      if (t.targetType === 'everyone' || !t.isAvailable) continue;
      const list = byType.get(t.targetType) ?? [];
      list.push({ userId: t.targetId, fullName: t.name, email: t.email ?? null });
      byType.set(t.targetType, list);
    }
    return byType;
  });

  chips(type: DashboardTargetTypeName): PersonOption[] {
    return this.chipsByType().get(type) ?? [];
  }

  note(type: 'role' | 'user' | 'group'): string | null {
    if (this.disabled()) return this.lockedNote();
    if (type === 'role' && this.lookups.roles() === null) return this.lookups.canListRoles ? 'The roles could not be loaded.' : LOOKUP_NOTES.roles;
    if (type === 'user' && !this.lookups.searchUsers) return LOOKUP_NOTES.users;
    if (type === 'group' && this.lookups.groups() === null) return LOOKUP_NOTES.groups;
    return null;
  }

  kind(type: DashboardTargetTypeName): string {
    return type === 'role' ? 'Role' : type === 'user' ? 'User' : type === 'group' ? 'Group' : 'Everyone';
  }

  /** The chosen ones of one kind become `people`; the other kinds and the unavailable ones stay. */
  set(type: DashboardTargetTypeName, people: PersonOption[]): void {
    const kept = this.targets().filter(t => t.targetType !== type || !t.isAvailable);
    this.targets.set([...kept, ...people.map((p): DraftTarget => ({
      targetType: type, targetId: p.userId, name: p.fullName, email: p.email ?? null, isAvailable: true,
    }))]);
  }

  setEveryone(on: boolean): void {
    const rest = this.targets().filter(t => t.targetType !== 'everyone');
    this.targets.set(on ? [{ targetType: 'everyone', targetId: '*', name: 'Everyone', isAvailable: true }, ...rest] : rest);
  }

  remove(target: DraftTarget): void {
    this.targets.set(this.targets().filter(t => !(t.targetType === target.targetType && t.targetId === target.targetId)));
  }
}
