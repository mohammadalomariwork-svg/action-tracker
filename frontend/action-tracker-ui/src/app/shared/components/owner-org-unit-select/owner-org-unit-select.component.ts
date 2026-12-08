import { ChangeDetectionStrategy, Component, computed, forwardRef, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { ProjectOrgUnitService } from '../../../services/project-org-unit.service';
import { orgUnitLabel } from '../../utils/owner-org-unit.util';

/** The project's own owning org unit, as the project response carries it. */
export interface CurrentOwnerOrgUnit {
  id: string | null | undefined;
  name: string | null | undefined;
}

/**
 * `<app-owner-org-unit-select>` (WO-2026-12 F-6, AM-1) — the optional "Owning org unit" of the project forms: the
 * project's department on the executive dashboards (a project without one counts as "Other"). A form control
 * (`formControlName` or `[(ngModel)]`), value = org unit id or null.
 *
 * Options: "None" plus every live org unit, depth-first and indented (`GET /api/projects/org-unit-options`, loaded
 * once and kept for five minutes). The project's current unit is always offered too — also when it is no longer in
 * the list (deleted since; the server accepts the unit a project already has). Forms send only what changed:
 * `ownerOrgUnitPatch` / `ownerOrgUnitCreate` (`shared/utils/owner-org-unit.util.ts`).
 */
@Component({
  selector: 'app-owner-org-unit-select',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [{
    provide: NG_VALUE_ACCESSOR,
    useExisting: forwardRef(() => OwnerOrgUnitSelectComponent),
    multi: true,
  }],
  template: `
    <label class="form-label" [for]="inputId()">{{ label() }}</label>
    <select class="form-select" [id]="inputId()"
            [disabled]="isDisabled()"
            [attr.aria-describedby]="hintId()"
            (change)="onSelect($any($event.target).value)"
            (blur)="onTouched()">
      <option value="" [selected]="!value()">None</option>
      @for (option of choices(); track option.id) {
        <option [value]="option.id" [selected]="sameId(option.id, value())">{{ option.label }}</option>
      }
    </select>
    <div class="oou-hint" [id]="hintId()">
      @if (failed()) {
        The org units could not be loaded. The current one is kept.
      } @else {
        Optional. The project's department on the executive dashboards; without one it counts as "Other".
      }
    </div>
  `,
  styles: [`
    :host { display: block; }
    .oou-hint { margin-top: .25rem; font-size: .8125rem; color: var(--t2); }
  `],
})
export class OwnerOrgUnitSelectComponent implements ControlValueAccessor {
  private readonly service = inject(ProjectOrgUnitService);

  /** The unit the edited project holds now (null on create). */
  readonly current = input<CurrentOwnerOrgUnit | null>(null);
  readonly inputId = input.required<string>();
  readonly label = input('Owning org unit');

  readonly value = signal<string | null>(null);
  readonly isDisabled = signal(false);
  readonly hintId = computed(() => `${this.inputId()}-hint`);

  /** undefined = loading, null = failed, else the list. */
  private readonly options = toSignal(this.service.options());
  readonly failed = computed(() => this.options() === null);

  readonly choices = computed(() => {
    const list = (this.options() ?? []).map(o => ({ id: o.id, label: orgUnitLabel(o) }));
    const current = this.current();
    if (current?.id && !list.some(o => this.sameId(o.id, current.id))) {
      const loaded = Array.isArray(this.options());
      const name = current.name || 'Current org unit';
      list.unshift({ id: current.id, label: loaded ? `${name} (no longer in the list)` : name });
    }
    return list;
  });

  sameId(a: string | null | undefined, b: string | null | undefined): boolean {
    return !!a && !!b && a.toLowerCase() === b.toLowerCase();
  }

  private onChange: (value: string | null) => void = () => {};
  onTouched: () => void = () => {};

  onSelect(raw: string): void {
    const next = raw || null;
    this.value.set(next);
    this.onChange(next);
  }

  writeValue(value: string | null | undefined): void {
    this.value.set(value || null);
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
