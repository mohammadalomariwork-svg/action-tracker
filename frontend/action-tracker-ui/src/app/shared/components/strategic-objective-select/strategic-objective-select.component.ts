import { ChangeDetectionStrategy, Component, computed, forwardRef, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { catchError, map, of, startWith, switchMap } from 'rxjs';

import { showErrorHere } from '../../../core/http/server-reason';
import { ProjectResponse, StrategicObjectiveOption } from '../../../features/projects/models/project.models';
import { ProjectService } from '../../../features/projects/services/project.service';

/** The edited project's own objective, as the project response carries it (WO-2026-15 ST-1). */
export interface CurrentStrategicObjective {
  id: string;
  statement: string | null | undefined;
  planId?: string | null;
  planName?: string | null;
  /** The objective's strategy is archived: the project keeps the objective while unchanged. */
  planArchived?: boolean | null;
}

/** The current objective of a project response, or null — every host maps it the same way. */
export function currentObjectiveOf(
  p: Pick<ProjectResponse, 'strategicObjectiveId' | 'strategicObjectiveStatement' | 'strategicObjectivePlanId'
    | 'strategicObjectivePlanName' | 'strategicObjectivePlanArchived'> | null | undefined,
): CurrentStrategicObjective | null {
  return p?.strategicObjectiveId
    ? {
        id: p.strategicObjectiveId,
        statement: p.strategicObjectiveStatement,
        planId: p.strategicObjectivePlanId,
        planName: p.strategicObjectivePlanName,
        planArchived: p.strategicObjectivePlanArchived,
      }
    : null;
}

/** The words of the archived mark, on every screen that shows an objective's strategy. */
export const ARCHIVED_STRATEGY = 'archived strategy';

export interface ObjectiveChoice {
  id: string;
  label: string;
}

export interface ObjectiveGroup {
  /** The strategy's id, or `current` for the project's objective the list no longer offers. */
  key: string;
  label: string;
  choices: ObjectiveChoice[];
}

const objectiveText = (code: string | null | undefined, statement: string | null | undefined) =>
  `${code ? code + ' — ' : ''}${statement || 'Current objective'}`;

/**
 * What the select offers: the objectives the server sent, grouped by strategy in the order it sent them (the
 * workspace's link order). The project's current objective, when the list does not hold it — its strategy was
 * archived, or the caller cannot read the workspace's list —, is offered only while it is the value: once changed,
 * it is not offered again (WO-2026-15 ST-2). Its group comes first and names the archived strategy.
 */
export function objectiveGroups(
  items: readonly StrategicObjectiveOption[] | null,
  current: CurrentStrategicObjective | null,
  value: string | null,
): ObjectiveGroup[] {
  const groups: ObjectiveGroup[] = [];
  const byPlan = new Map<string, ObjectiveGroup>();
  for (const o of items ?? []) {
    let group = byPlan.get(o.strategicPlanId);
    if (!group) {
      group = { key: o.strategicPlanId, label: o.strategicPlanName, choices: [] };
      byPlan.set(o.strategicPlanId, group);
      groups.push(group);
    }
    group.choices.push({ id: o.id, label: objectiveText(o.objectiveCode, o.statement) });
  }
  if (current && current.id === value && !(items ?? []).some(o => o.id === current.id)) {
    const archived = current.planArchived === true;
    const plan = current.planName || 'Current objective';
    groups.unshift({
      key: 'current',
      label: archived ? `${plan} (${ARCHIVED_STRATEGY})` : plan,
      choices: [{ id: current.id, label: `${objectiveText(null, current.statement)}${archived ? ` (${ARCHIVED_STRATEGY})` : ''}` }],
    });
  }
  return groups;
}

type ObjectiveLoad =
  | { state: 'idle' }
  | { state: 'loading' }
  | { state: 'ready'; items: StrategicObjectiveOption[] }
  | { state: 'failed'; message: string };

/**
 * `<app-strategic-objective-select>` (WO-2026-15 ST-2) — the "Strategic Objective" field of the four project edit
 * screens (project form page, project page drawer, My Projects drawers, workspace page drawer), so they cannot
 * differ. A form control (`formControlName` or `[(ngModel)]`), value = objective id or null. The host shows it only
 * for a strategic project and keeps its own required check; the field says "Required" once touched or when the host
 * tried to save (`showErrors`).
 *
 * It loads the workspace's objectives itself (`GET /projects/strategic-objectives-for-workspace/:id` — those of the
 * linked strategies that are not archived) and groups them by strategy. The project's current objective (`current`)
 * stays selected when the list does not hold it, marked "archived strategy" when its strategy was archived; once
 * changed, it is not offered again (the server keeps an unchanged objective and refuses an archived one that is set
 * or changed). `locked`: a caller who reaches the project only through a project role cannot read the workspace's
 * list (404) — the current objective is shown and kept, nothing is loaded.
 */
@Component({
  selector: 'app-strategic-objective-select',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [{
    provide: NG_VALUE_ACCESSOR,
    useExisting: forwardRef(() => StrategicObjectiveSelectComponent),
    multi: true,
  }],
  template: `
    <label class="form-label" [for]="inputId()">Strategic Objective <span class="text-danger" aria-hidden="true">*</span></label>
    <select class="form-select" [id]="inputId()"
            [class.is-invalid]="showRequired()"
            [disabled]="selectDisabled()"
            aria-required="true"
            [attr.aria-invalid]="showRequired() ? 'true' : null"
            [attr.aria-describedby]="describedBy()"
            (change)="onSelect($any($event.target).value)"
            (blur)="onBlur()">
      <option value="" [selected]="!value()">-- Select --</option>
      @for (group of groups(); track group.key) {
        <optgroup [label]="group.label">
          @for (choice of group.choices; track choice.id) {
            <option [value]="choice.id" [selected]="choice.id === value()">{{ choice.label }}</option>
          }
        </optgroup>
      }
    </select>
    @if (showRequired()) {
      <div class="invalid-feedback d-block" [id]="errorId()">Required for strategic projects.</div>
    }
    <div class="sos-hint" [id]="hintId()">
      @if (selectedStrategy(); as s) {
        <span class="sos-strategy">
          Strategy: {{ s.name }}
          @if (s.archived) {
            <span class="badge bg-secondary">Archived strategy</span>
          }
        </span>
        @if (s.archived) {
          <span class="sos-note">The project keeps this objective while it is unchanged; once you choose another, it cannot be chosen again.</span>
        }
      }
      @if (locked()) {
        <span class="sos-note">Kept as it is: only people who see the workspace can choose another objective.</span>
      } @else if (!workspaceId()) {
        <span class="sos-note">Choose the workspace first.</span>
      } @else {
        @switch (load().state) {
          @case ('loading') {
            <span class="sos-note" role="status"><span class="spinner-border spinner-border-sm me-1" aria-hidden="true"></span>Loading objectives…</span>
          }
          @case ('failed') {
            <span class="sos-error" role="alert">{{ loadError() }}</span>
          }
          @case ('ready') {
            @if (offeredCount() === 0) {
              <span class="sos-note">No objectives to choose from: this workspace has no linked strategy that is not archived, or its strategies have no objectives. Workspace admins link strategies on the workspace settings page.</span>
            } @else if (!value()) {
              <span class="sos-note">Objectives of this workspace's strategies that are not archived, grouped by strategy.</span>
            }
          }
        }
      }
    </div>
  `,
  styles: [`
    :host { display: block; }
    .sos-hint { margin-top: .25rem; font-size: .8125rem; color: var(--t2); display: flex; flex-direction: column; gap: .15rem; }
    .sos-strategy { display: inline-flex; align-items: center; flex-wrap: wrap; gap: .35rem; color: var(--t1); overflow-wrap: anywhere; }
    .sos-error { color: var(--err); }
  `],
})
export class StrategicObjectiveSelectComponent implements ControlValueAccessor {
  private readonly projects = inject(ProjectService);

  /** The workspace whose linked strategies' objectives are offered (create forms: the chosen one). */
  readonly workspaceId = input<string | null | undefined>(null);
  /** The objective the edited project holds now (null on create). */
  readonly current = input<CurrentStrategicObjective | null>(null);
  readonly inputId = input.required<string>();
  /** WO-2026-11 P-2: the caller reaches the project only through a project role — show and keep the current one. */
  readonly locked = input(false);
  /** The host tried to save: say "Required" even before the field was touched. */
  readonly showErrors = input(false);

  readonly value = signal<string | null>(null);
  readonly isDisabled = signal(false);
  private readonly touched = signal(false);

  readonly hintId = computed(() => `${this.inputId()}-hint`);
  readonly errorId = computed(() => `${this.inputId()}-error`);

  readonly load = toSignal(
    toObservable(computed(() => (this.locked() ? null : this.workspaceId() || null))).pipe(
      switchMap(id => !id
        ? of<ObjectiveLoad>({ state: 'idle' })
        : this.projects.getStrategicObjectivesForWorkspace(id).pipe(
            map(res => ({ state: 'ready', items: res.data ?? [] }) as ObjectiveLoad),
            catchError((err: HttpErrorResponse) => of<ObjectiveLoad>({
              state: 'failed',
              message: showErrorHere(err) ?? "This workspace's strategic objectives could not be loaded.",
            })),
            startWith<ObjectiveLoad>({ state: 'loading' }),
          )),
    ),
    { initialValue: { state: 'idle' } as ObjectiveLoad },
  );

  private readonly items = computed(() => {
    const l = this.load();
    return l.state === 'ready' ? l.items : null;
  });

  readonly loadError = computed(() => {
    const l = this.load();
    return l.state === 'failed' ? l.message : null;
  });

  readonly groups = computed(() => objectiveGroups(this.items(), this.current(), this.value()));
  /** Objectives the list offers (the current one kept aside is not counted). */
  readonly offeredCount = computed(() => this.items()?.length ?? 0);

  /** The selected objective's strategy, with its archived mark. */
  readonly selectedStrategy = computed<{ name: string; archived: boolean } | null>(() => {
    const id = this.value();
    if (!id) return null;
    const offered = this.items()?.find(o => o.id === id);
    if (offered) return { name: offered.strategicPlanName, archived: false };
    const current = this.current();
    if (current?.id === id && current.planName) return { name: current.planName, archived: current.planArchived === true };
    return null;
  });

  readonly selectDisabled = computed(() =>
    this.isDisabled() || this.locked() || !this.workspaceId() || this.groups().length === 0);

  readonly showRequired = computed(() =>
    !this.locked() && !this.value() && (this.touched() || this.showErrors()));

  readonly describedBy = computed(() => (this.showRequired() ? `${this.errorId()} ${this.hintId()}` : this.hintId()));

  private onChange: (value: string | null) => void = () => {};
  private onTouched: () => void = () => {};

  onSelect(raw: string): void {
    const next = raw || null;
    this.value.set(next);
    this.touched.set(true);
    this.onChange(next);
  }

  onBlur(): void {
    this.touched.set(true);
    this.onTouched();
  }

  /** A value set by the host (a drawer opened, a form reset) starts the field afresh. */
  writeValue(value: string | null | undefined): void {
    this.value.set(value || null);
    this.touched.set(false);
  }

  registerOnChange(fn: (value: string | null) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(disabled: boolean): void {
    this.isDisabled.set(disabled);
  }
}
