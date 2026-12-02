import { ChangeDetectionStrategy, Component, computed, effect, input, output, signal, untracked } from '@angular/core';

import { WidgetKey, WidgetSettingField, WidgetSettingValues } from '../../../models/dashboard-widget.model';
import { catalogEntry, isValidSetting } from './widget-catalog';

let nextFormId = 0;

/**
 * The settings form of one widget (WO-2026-11 D-2), drawn from its catalogue schema:
 * one whole-number field per setting, with its range and default. A value outside the
 * range is refused here as the server refuses it (WidgetSettings.Normalize); an empty
 * field means "use the default" and is left out of the value. Emits `valueChange` with
 * the settings to store whenever every field is valid.
 */
@Component({
  selector: 'app-widget-settings-form',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (fields().length === 0) {
      <p class="wsf-none">This widget has no settings.</p>
    } @else {
      @for (f of fields(); track f.name) {
        <div class="wsf-field">
          <label class="form-label" [for]="id + f.name">{{ f.label }}</label>
          <input class="form-control form-control-sm" type="number" inputmode="numeric" step="1"
                 [id]="id + f.name" [min]="f.min" [max]="f.max" [placeholder]="'' + f.default"
                 [value]="text()[f.name] ?? ''"
                 [attr.aria-invalid]="errorOf(f) ? 'true' : null"
                 [attr.aria-describedby]="id + f.name + '-hint'"
                 (input)="edit(f, $any($event.target).value)" />
          <small class="wsf-hint" [id]="id + f.name + '-hint'">
            @if (errorOf(f); as error) {
              <span class="wsf-error">{{ error }}</span>
            } @else {
              {{ f.min }}–{{ f.max }}; empty uses the default ({{ f.default }}).
            }
          </small>
        </div>
      }
    }
  `,
  styleUrl: './widget-settings-form.component.scss',
})
export class WidgetSettingsFormComponent {
  readonly key   = input.required<WidgetKey>();
  /** The stored settings. */
  readonly value = input<WidgetSettingValues>({});
  /** The settings to store (only fields that hold a value). Emitted while every field is valid. */
  readonly valueChange = output<WidgetSettingValues>();
  /** Whether every field is valid — a host disables its Save button otherwise. */
  readonly validChange = output<boolean>();

  readonly id = `wsf-${++nextFormId}-`;

  readonly fields = computed<WidgetSettingField[]>(() => catalogEntry(this.key())?.settings ?? []);

  /** What each field shows, as typed. */
  readonly text = signal<Record<string, string | undefined>>({});

  constructor() {
    // A new stored value (or another widget) resets what the fields show.
    effect(() => {
      const value = this.value();
      const fields = this.fields();
      untracked(() => this.text.set(Object.fromEntries(
        fields.filter(f => value[f.name] != null).map(f => [f.name, String(value[f.name])]))));
    });
  }

  /** The message for a field whose text is not a whole number in range; null when it is valid or empty. */
  errorOf(field: WidgetSettingField): string | null {
    const raw = (this.text()[field.name] ?? '').trim();
    if (raw === '') return null;
    return isValidSetting(field, Number(raw))
      ? null
      : `${field.label} must be a whole number from ${field.min} to ${field.max}.`;
  }

  edit(field: WidgetSettingField, raw: string): void {
    this.text.update(t => ({ ...t, [field.name]: raw }));
    const valid = this.fields().every(f => this.errorOf(f) == null);
    this.validChange.emit(valid);
    if (!valid) return;
    const settings: Record<string, number> = {};
    for (const f of this.fields()) {
      const text = (this.text()[f.name] ?? '').trim();
      if (text !== '') settings[f.name] = Number(text);
    }
    this.valueChange.emit(settings);
  }
}
