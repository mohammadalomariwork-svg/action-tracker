import { InjectionToken } from '@angular/core';
import CATALOG_JSON from './widget-catalog.json';
import {
  IntegerSettingField, WidgetCatalogEntry, WidgetKey, WidgetSettingField, WidgetSettingValue, WidgetSettingValues,
} from '../../../models/dashboard-widget.model';

/**
 * The client's copy of the widget catalogue (WidgetCatalog.cs, WO-2026-11 D-1 / D-2):
 * every key in palette order with its default column span and settings schema.
 * widget-catalog.json must equal the server's catalogue — change both together;
 * WidgetCatalogClientCopyTests (backend) compares them. A whole-number setting is written without `type`; the
 * WO-2026-12 F-6 types carry `"type": "boolean" | "choice" | "multiChoice"` and, for the choices, `options`.
 */
export const WIDGET_CATALOG: readonly WidgetCatalogEntry[] = CATALOG_JSON as unknown as WidgetCatalogEntry[];

/**
 * The catalogue the settings form reads (WO-2026-12 F-6). The app uses the client copy; a spec provides its own
 * entries to draw setting types no catalogue widget uses yet.
 */
export const WIDGET_SETTINGS_CATALOG = new InjectionToken<readonly WidgetCatalogEntry[]>('WIDGET_SETTINGS_CATALOG', {
  providedIn: 'root',
  factory: () => WIDGET_CATALOG,
});

const BY_KEY = new Map<string, WidgetCatalogEntry>(WIDGET_CATALOG.map(e => [e.key, e]));

/** The catalogue entry of `key`, or null when the catalogue has none. */
export function catalogEntry(key: string): WidgetCatalogEntry | null {
  return BY_KEY.get(key) ?? null;
}

/** The setting `name` of widget `key`; throws for a setting the catalogue does not define (a programming error). */
export function settingField(key: WidgetKey, name: string): WidgetSettingField {
  const field = catalogEntry(key)?.settings.find(s => s.name === name);
  if (!field) throw new Error(`Widget "${key}" has no setting "${name}".`);
  return field;
}

/** The field's type; a whole-number field of the client copy has none. */
export function settingType(field: WidgetSettingField): 'integer' | 'boolean' | 'choice' | 'multiChoice' {
  return field.type ?? 'integer';
}

const optionValues = (field: { options: { value: string }[] }) => field.options.map(o => o.value).join(', ');

/**
 * Why `value` is not a valid value of `field` — the end of a sentence that starts with the setting's label — or
 * null when it is. The client copy of `WidgetSettings.Problem` (server): change both together.
 */
export function settingProblem(field: WidgetSettingField, value: unknown): string | null {
  switch (field.type ?? 'integer') {
    case 'integer': {
      const f = field as IntegerSettingField;
      return typeof value === 'number' && Number.isInteger(value) && value >= f.min && value <= f.max
        ? null : `must be a whole number from ${f.min} to ${f.max}`;
    }
    case 'boolean':
      return typeof value === 'boolean' ? null : 'must be true or false';
    case 'choice': {
      const f = field as Extract<WidgetSettingField, { type: 'choice' }>;
      return typeof value === 'string' && f.options.some(o => o.value === value) ? null : `must be one of: ${optionValues(f)}`;
    }
    case 'multiChoice': {
      const f = field as Extract<WidgetSettingField, { type: 'multiChoice' }>;
      if (!Array.isArray(value) || value.length === 0) return `must be a list of at least one of: ${optionValues(f)}`;
      const seen = new Set<string>();
      for (const item of value) {
        if (typeof item !== 'string' || !f.options.some(o => o.value === item)) return `must list only these values: ${optionValues(f)}`;
        if (seen.has(item)) return `lists "${item}" more than once`;
        seen.add(item);
      }
      return null;
    }
  }
}

/** True when `value` is a whole number inside the setting's range — the server's rule (WidgetSettings.Normalize). */
export function isValidSetting(field: WidgetSettingField, value: unknown): value is number {
  return settingType(field) === 'integer' && settingProblem(field, value) === null;
}

/**
 * A setting's value: the stored one when it is valid, else the catalogue default — the same fallback the server's
 * providers use (`WidgetSettingValues.Int` / `Bool` / `Choice` / `Choices`).
 */
export function readSetting(field: WidgetSettingField, stored: unknown): WidgetSettingValue {
  return settingProblem(field, stored) === null ? stored as WidgetSettingValue : field.default;
}

/** A whole-number setting's value (stored when valid, else the default). Throws for a setting of another type. */
export function settingValue(key: WidgetKey, settings: WidgetSettingValues | null | undefined, name: string): number {
  const field = settingField(key, name);
  if (settingType(field) !== 'integer') throw new Error(`Setting "${name}" of widget "${key}" is not a whole number.`);
  return readSetting(field, settings?.[name]) as number;
}

/** A switch setting's value (WO-2026-12 F-6). */
export function settingBool(key: WidgetKey, settings: WidgetSettingValues | null | undefined, name: string): boolean {
  const field = settingField(key, name);
  if (field.type !== 'boolean') throw new Error(`Setting "${name}" of widget "${key}" is not a switch.`);
  return readSetting(field, settings?.[name]) as boolean;
}

/** A choice setting's value (WO-2026-12 F-6). */
export function settingChoice(key: WidgetKey, settings: WidgetSettingValues | null | undefined, name: string): string {
  const field = settingField(key, name);
  if (field.type !== 'choice') throw new Error(`Setting "${name}" of widget "${key}" is not a choice.`);
  return readSetting(field, settings?.[name]) as string;
}

/** A multiple-choice setting's values, in the stored order (WO-2026-12 F-6). */
export function settingChoices(key: WidgetKey, settings: WidgetSettingValues | null | undefined, name: string): readonly string[] {
  const field = settingField(key, name);
  if (field.type !== 'multiChoice') throw new Error(`Setting "${name}" of widget "${key}" is not a multiple choice.`);
  return readSetting(field, settings?.[name]) as readonly string[];
}

/** A value as words: the number, "On" / "Off", or the options' labels. */
export function settingText(field: WidgetSettingField, value: WidgetSettingValue): string {
  switch (field.type ?? 'integer') {
    case 'boolean':
      return value === true ? 'On' : 'Off';
    case 'choice':
    case 'multiChoice': {
      const options = (field as { options: { value: string; label: string }[] }).options;
      const label = (v: string) => options.find(o => o.value === v)?.label ?? v;
      return Array.isArray(value) ? value.map(label).join(', ') : label(String(value));
    }
    default:
      return String(value);
  }
}
