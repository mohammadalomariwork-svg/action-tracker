import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';

import { DashboardDataContext, DashboardProjectOption, DashboardWorkspaceOption } from '../../../models/dashboard-widget.model';
import { CHOOSE_DEPARTMENT, CHOOSE_PROJECT } from '../../../shared/utils/dashboard-context.util';

/** What the picker asks for. */
export type PickerKind = 'office' | 'department' | 'project';

/** The picker's kind for an answer: the office first (without it there is nothing to choose from), then the parameter. */
export function pickerKind(context: DashboardDataContext | null): PickerKind | null {
  if (!context) return null;
  if (context.officeState !== 'Ready') return 'office';
  return context.missing ?? null;
}

/**
 * What a dashboard shows instead of figures it cannot compute yet (WO-2026-12 F-8): a workspace to choose when the
 * dashboard's office is not settled (AM-1: the workspace selector doubles as the office choice), else the department or
 * the project the dashboard requires. A department or project in the address that is not available — unknown, hidden
 * or filtered out — gets one and the same sentence, never a name.
 */
@Component({
  selector: 'app-dashboard-picker',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="pk" [class.pk--inline]="inline()" [attr.aria-labelledby]="'pk-title'">
      @switch (kind()) {
        @case ('office') {
          <h2 class="pk__title" id="pk-title"><i class="bi bi-building" aria-hidden="true"></i>
            {{ context().officeState === 'ChooseWorkspace' ? 'Choose a workspace' : 'No workspace to show' }}</h2>
          <p class="pk__text">{{ context().officeMessage }}</p>
          <!-- Only a choice the server asks for: a pinned office the viewer cannot see is "not available" too, and no choice changes it. -->
          @if (context().officeState === 'ChooseWorkspace' && workspaces().length > 0) {
            <ul class="pk__list" aria-label="Workspaces">
              @for (w of workspaces(); track w.id) {
                <li><button type="button" class="pk__choice" (click)="workspace.emit(w.id)">{{ w.title }}</button></li>
              }
            </ul>
          }
        }
        @case ('department') {
          <h2 class="pk__title" id="pk-title"><i class="bi bi-diagram-3" aria-hidden="true"></i> {{ chooseDepartment }}</h2>
          @if (context().departmentUnavailable) {
            <p class="pk__text pk__text--note" role="status">The department in the address is not available.</p>
          }
          @if (context().departments.length > 0) {
            <ul class="pk__list" aria-label="Departments">
              @for (d of context().departments; track d.key) {
                <li><button type="button" class="pk__choice" (click)="department.emit(d.key)">{{ d.name }}</button></li>
              }
            </ul>
          } @else {
            <p class="pk__text">No department holds a project you can see here.</p>
          }
        }
        @case ('project') {
          <h2 class="pk__title" id="pk-title"><i class="bi bi-kanban" aria-hidden="true"></i> {{ chooseProject }}</h2>
          @if (context().projectUnavailable) {
            <p class="pk__text pk__text--note" role="status">The project in the address is not available.</p>
          }
          @if (projects().length > 0) {
            @if (projects().length > 8) {
              <label class="pk__search">
                <span class="visually-hidden">Find a project</span>
                <input id="pk-search" type="search" class="form-control form-control-sm" placeholder="Find a project by code or name"
                       [value]="search()" (input)="search.set($any($event.target).value)" />
              </label>
            }
            <ul class="pk__list pk__list--rows" aria-label="Projects">
              @for (p of shown(); track p.id) {
                <li>
                  <button type="button" class="pk__choice pk__choice--row" (click)="project.emit(p.id)">
                    <!-- The hidden commas keep the parts apart in the button's spoken name. -->
                    <span class="pk__code">{{ p.code }}</span><span class="visually-hidden">, </span>
                    <span class="pk__name">{{ p.name }}</span><span class="visually-hidden">, </span>
                    @if (p.departmentName) { <span class="pk__dept">{{ p.departmentName }}</span><span class="visually-hidden">, </span> }
                    <span class="pk__rag" [attr.data-rag]="p.rag ?? 'none'">{{ p.rag ?? 'No RAG' }}</span>
                  </button>
                </li>
              } @empty {
                <li class="pk__text">No project matches "{{ search() }}".</li>
              }
            </ul>
          } @else {
            <p class="pk__text">There is no project you can see here{{ narrowed() ? ' with these filters' : '' }}.</p>
          }
        }
      }
    </section>
  `,
  styleUrl: './dashboard-picker.component.scss',
})
export class DashboardPickerComponent {
  readonly context    = input.required<DashboardDataContext>();
  readonly workspaces = input<readonly DashboardWorkspaceOption[]>([]);
  /** Above the figures (the office is not settled, nothing required is missing) rather than in their place. */
  readonly inline     = input(false);

  readonly workspace  = output<string>();
  readonly department = output<string>();
  readonly project    = output<string>();

  readonly chooseDepartment = CHOOSE_DEPARTMENT.replace(/\.$/, '');
  readonly chooseProject = CHOOSE_PROJECT.replace(/\.$/, '');

  readonly kind = computed(() => pickerKind(this.context()));
  readonly search = signal('');
  readonly projects = computed<readonly DashboardProjectOption[]>(() => this.context().projects ?? []);
  readonly narrowed = computed(() => !!(this.context().departmentId || this.context().projectType || this.context().rag));

  readonly shown = computed(() => {
    const term = this.search().trim().toLowerCase();
    return term
      ? this.projects().filter(p => p.code.toLowerCase().includes(term) || p.name.toLowerCase().includes(term))
      : this.projects();
  });
}
