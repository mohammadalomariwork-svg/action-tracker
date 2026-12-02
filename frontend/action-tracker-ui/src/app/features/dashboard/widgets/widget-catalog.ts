import CATALOG_JSON from './widget-catalog.json';
import {
  WidgetCatalogEntry, WidgetKey, WidgetSettingField, WidgetSettingValues,
} from '../../../models/dashboard-widget.model';

/**
 * The client's copy of the widget catalogue (WidgetCatalog.cs, WO-2026-11 D-1 / D-2):
 * every key in palette order with its default column span and settings schema.
 * widget-catalog.json must equal the server's catalogue — change both together;
 * WidgetCatalogClientCopyTests (backend) compares them.
 */
export const WIDGET_CATALOG: readonly WidgetCatalogEntry[] = CATALOG_JSON as WidgetCatalogEntry[];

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

/** True when `value` is a whole number inside the setting's range — the server's rule (WidgetSettings.Normalize). */
export function isValidSetting(field: WidgetSettingField, value: unknown): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= field.min && value <= field.max;
}

/**
 * A setting's value: the stored one when it is valid, else the catalogue default —
 * the same fallback the server's providers use (WidgetSettingValues.Int).
 */
export function settingValue(key: WidgetKey, settings: WidgetSettingValues | null | undefined, name: string): number {
  const field = settingField(key, name);
  const stored = settings?.[name];
  return isValidSetting(field, stored) ? stored : field.default;
}
