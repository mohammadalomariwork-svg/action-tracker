import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';

import {
  BooleanSettingField, ChoiceSettingField, IntegerSettingField, MultiChoiceSettingField, WidgetKey, WidgetSettingField,
  WidgetSettingValue, WidgetSettingValues,
} from '../../../models/dashboard-widget.model';
import { WIDGET_SETTINGS_CATALOG, settingProblem, settingText, settingType } from './widget-catalog';

let nextFormId = 0;

/** What a field holds while it is edited; undefined = "use the default" (left out of the stored settings). */
type Held = string | boolean | readonly string[] | undefined;

/**
 * The settings form of one widget (WO-2026-11 D-2; the switch and the two choice types since WO-2026-12 F-6), drawn
 * from its catalogue schema (`WIDGET_SETTINGS_CATALOG`):
 * - a whole number — a number field with its range; empty = the default;
 * - a switch — on / off, the default until it is changed; "Use the default" leaves it out again;
 * - a choice — a dropdown whose first entry is the default;
 * - a multiple choice — a checkbox per option, the default ones ticked until one is changed; at least one.
 * A value the server would refuse is refused here with the same rule (`settingProblem`, the copy of
 * `WidgetSettings.Problem`). Emits `valueChange` with the settings to store (only fields that hold a value)
 * whenever every field is valid, and `validChange` after each edit.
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
        @switch (typeOf(f)) {
          @case ('boolean') {
            <div class="wsf-field">
              <div class="form-check form-switch">
                <input class="form-check-input" type="checkbox" role="switch" [id]="id + f.name"
                       [checked]="boolOf(f)" (change)="set(f, $any($event.target).checked)"
                       [attr.aria-describedby]="id + f.name + '-hint'" />
                <label class="form-check-label" [for]="id + f.name">{{ f.label }}</label>
              </div>
              <small class="wsf-hint" [id]="id + f.name + '-hint'">
                @if (held()[f.name] === undefined) { Uses the default ({{ text(f, f.default) }}). } @else { Default: {{ text(f, f.default) }}. }
                @if (held()[f.name] !== undefined) {
                  <button type="button" class="wsf-reset" (click)="set(f, undefined)">Use the default</button>
                }
              </small>
            </div>
          }
          @case ('choice') {
            <div class="wsf-field">
              <label class="form-label" [for]="id + f.name">{{ f.label }}</label>
              <select class="form-select form-select-sm wsf-select" [id]="id + f.name"
                      [attr.aria-describedby]="id + f.name + '-hint'"
                      (change)="set(f, $any($event.target).value || undefined)">
                <option value="" [selected]="held()[f.name] === undefined">Default ({{ text(f, f.default) }})</option>
                @for (o of optionsOf(f); track o.value) {
                  <option [value]="o.value" [selected]="held()[f.name] === o.value">{{ o.label }}</option>
                }
              </select>
              <small class="wsf-hint" [id]="id + f.name + '-hint'">The first entry uses the default.</small>
            </div>
          }
          @case ('multiChoice') {
            <fieldset class="wsf-field wsf-group" [attr.aria-describedby]="id + f.name + '-hint'">
              <legend class="form-label">{{ f.label }}</legend>
              @for (o of optionsOf(f); track o.value) {
                <div class="form-check">
                  <input class="form-check-input" type="checkbox" [id]="id + f.name + '-' + o.value"
                         [checked]="choicesOf(f).includes(o.value)" (change)="toggle(f, o.value, $any($event.target).checked)"
                         [attr.aria-invalid]="errorOf(f) ? 'true' : null" />
                  <label class="form-check-label" [for]="id + f.name + '-' + o.value">{{ o.label }}</label>
                </div>
              }
              <small class="wsf-hint" [id]="id + f.name + '-hint'">
                @if (errorOf(f); as error) {
                  <span class="wsf-error">{{ error }}</span>
                } @else if (held()[f.name] === undefined) {
                  Uses the default ({{ text(f, f.default) }}).
                } @else {
                  Default: {{ text(f, f.default) }}.
                  <button type="button" class="wsf-reset" (click)="set(f, undefined)">Use the default</button>
                }
              </small>
            </fieldset>
          }
          @default {
            <div class="wsf-field">
              <label class="form-label" [for]="id + f.name">{{ f.label }}</label>
              <input class="form-control form-control-sm" type="number" inputmode="numeric" step="1"
                     [id]="id + f.name" [min]="rangeOf(f).min" [max]="rangeOf(f).max" [placeholder]="'' + f.default"
                     [value]="held()[f.name] ?? ''"
                     [attr.aria-invalid]="errorOf(f) ? 'true' : null"
                     [attr.aria-describedby]="id + f.name + '-hint'"
                     (input)="set(f, $any($event.target).value)" />
              <small class="wsf-hint" [id]="id + f.name + '-hint'">
                @if (errorOf(f); as error) {
                  <span class="wsf-error">{{ error }}</span>
                } @else {
                  {{ rangeOf(f).min }}–{{ rangeOf(f).max }}; empty uses the default ({{ f.default }}).
                }
              </small>
            </div>
          }
        }
      }
    }
  `,
  styleUrl: './widget-settings-form.component.scss',
})
export class WidgetSettingsFormComponent {
  private readonly catalog = inject(WIDGET_SETTINGS_CATALOG);

  readonly key   = input.required<WidgetKey>();
  /** The stored settings. */
  readonly value = input<WidgetSettingValues>({});
  /** The settings to store (only fields that hold a value). Emitted while every field is valid. */
  readonly valueChange = output<WidgetSettingValues>();
  /** Whether every field is valid — a host disables its Save button otherwise. */
  readonly validChange = output<boolean>();

  readonly id = `wsf-${++nextFormId}-`;

  readonly fields = computed<WidgetSettingField[]>(() => this.catalog.find(e => e.key === this.key())?.settings ?? []);

  /** What each field holds: the text of a number field as typed; a switch, choice or list once changed. */
  readonly held = signal<Record<string, Held>>({});

  readonly typeOf = settingType;
  readonly text = (f: WidgetSettingField, v: WidgetSettingValue) => settingText(f, v);

  constructor() {
    // A new stored value (or another widget) resets what the fields hold. A stored value of the wrong type is
    // shown as the default (the server reads it as the default too).
    effect(() => {
      const value = this.value();
      const fields = this.fields();
      untracked(() => this.held.set(Object.fromEntries(fields.flatMap((f): [string, Held][] => {
        const v = value[f.name];
        if (v == null) return [];
        switch (settingType(f)) {
          case 'integer': return [[f.name, String(v)]];
          case 'boolean': return typeof v === 'boolean' ? [[f.name, v]] : [];
          case 'choice': return settingProblem(f, v) === null ? [[f.name, v as string]] : [];
          case 'multiChoice': return settingProblem(f, v) === null ? [[f.name, [...(v as string[])]]] : [];
        }
      }))));
    });
  }

  rangeOf(f: WidgetSettingField): IntegerSettingField {
    return f as IntegerSettingField;
  }

  optionsOf(f: WidgetSettingField): { value: string; label: string }[] {
    return (f as ChoiceSettingField | MultiChoiceSettingField).options ?? [];
  }

  boolOf(f: WidgetSettingField): boolean {
    const held = this.held()[f.name];
    return typeof held === 'boolean' ? held : (f as BooleanSettingField).default;
  }

  /** The ticked options of a multiple choice: what it holds, else the default. */
  choicesOf(f: WidgetSettingField): readonly string[] {
    const held = this.held()[f.name];
    return Array.isArray(held) ? held : (f as MultiChoiceSettingField).default;
  }

  /** The message for a field whose value the server would refuse; null when it is valid or uses the default. */
  errorOf(field: WidgetSettingField): string | null {
    const held = this.held()[field.name];
    if (held === undefined) return null;
    switch (settingType(field)) {
      case 'integer': {
        const raw = String(held).trim();
        if (raw === '') return null;
        const f = field as IntegerSettingField;
        return settingProblem(f, Number(raw)) === null ? null : `${f.label} must be a whole number from ${f.min} to ${f.max}.`;
      }
      case 'multiChoice':
        return (held as readonly string[]).length === 0 ? `Choose at least one: ${field.label.toLowerCase()}.` : null;
      default:
        return null;
    }
  }

  set(field: WidgetSettingField, value: Held): void {
    this.held.update(h => ({ ...h, [field.name]: value }));
    this.emit();
  }

  /**
   * Ticks or unticks one option. The server keeps a multiple choice in the order chosen, so the list keeps its
   * order and a newly ticked option goes last.
   */
  toggle(field: WidgetSettingField, option: string, on: boolean): void {
    const current = this.choicesOf(field);
    const next = on
      ? (current.includes(option) ? [...current] : [...current, option])
      : current.filter(v => v !== option);
    this.set(field, next);
  }

  private emit(): void {
    const valid = this.fields().every(f => this.errorOf(f) == null);
    this.validChange.emit(valid);
    if (!valid) return;
    const settings: Record<string, WidgetSettingValue> = {};
    for (const f of this.fields()) {
      const held = this.held()[f.name];
      if (held === undefined) continue;
      if (settingType(f) === 'integer') {
        const text = String(held).trim();
        if (text !== '') settings[f.name] = Number(text);
      } else {
        settings[f.name] = held;
      }
    }
    this.valueChange.emit(settings);
  }
}
