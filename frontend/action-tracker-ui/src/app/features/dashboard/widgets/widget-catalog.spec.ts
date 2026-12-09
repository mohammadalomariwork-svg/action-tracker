import { WidgetSettingField } from '../../../models/dashboard-widget.model';
import {
  WIDGET_CATALOG, isValidSetting, readSetting, settingBool, settingChoice, settingChoices, settingProblem, settingText,
  settingType, settingValue,
} from './widget-catalog';
import { f6 } from '../../../shared/testing/f6-fixtures';

// WO-2026-12 F-6 step 2: the client copy of WidgetSettings.Problem (server) — the same cases as
// WidgetSettingTypesTests — and the readers that fall back to the default as the server's providers do.
describe('widget-catalog setting rules (WO-2026-12 F-6)', () => {
  const [topN, showDone, groupBy, columns] = f6().settingsEntry.settings as WidgetSettingField[];
  const values = 'department, classification, sponsor';

  it('reads the type; a whole number of the client copy has none, the API writes "integer"', () => {
    expect([topN, showDone, groupBy, columns].map(settingType)).toEqual(['integer', 'boolean', 'choice', 'multiChoice']);
    expect(settingType({ name: 'n', label: 'N', min: 1, max: 9, default: 3 })).toBe('integer');
    // WO-2026-12 W-1: the portfolio widgets are the first to use the three F-6 types.
    expect([...new Set(WIDGET_CATALOG.flatMap(e => e.settings).map(settingType))].sort())
      .toEqual(['boolean', 'choice', 'integer', 'multiChoice']);
  });

  it('accepts what the server accepts', () => {
    expect(settingProblem(topN, 1)).toBeNull();
    expect(settingProblem(topN, 50)).toBeNull();
    expect(settingProblem(showDone, true)).toBeNull();
    expect(settingProblem(showDone, false)).toBeNull();
    expect(settingProblem(groupBy, 'sponsor')).toBeNull();
    expect(settingProblem(columns, ['sponsor'])).toBeNull();
    expect(settingProblem(columns, ['classification', 'department', 'sponsor'])).toBeNull();
  });

  it('refuses what the server refuses, in its words', () => {
    const cases: Array<[WidgetSettingField, unknown, string]> = [
      [showDone, 1, 'must be true or false'],
      [showDone, 'true', 'must be true or false'],
      [groupBy, 'Department', `must be one of: ${values}`],
      [groupBy, ['sponsor'], `must be one of: ${values}`],
      [columns, [], `must be a list of at least one of: ${values}`],
      [columns, 'sponsor', `must be a list of at least one of: ${values}`],
      [columns, ['sponsor', 'other'], `must list only these values: ${values}`],
      [columns, ['sponsor', 1], `must list only these values: ${values}`],
      [columns, ['sponsor', 'sponsor'], 'lists "sponsor" more than once'],
      [topN, 0, 'must be a whole number from 1 to 50'],
      [topN, 51, 'must be a whole number from 1 to 50'],
      [topN, 7.5, 'must be a whole number from 1 to 50'],
      [topN, '7', 'must be a whole number from 1 to 50'],
    ];
    for (const [field, value, message] of cases) {
      expect(settingProblem(field, value)).withContext(`${field.name} = ${JSON.stringify(value)}`).toBe(message);
    }
  });

  it('reads an invalid or missing stored value as the default', () => {
    expect(readSetting(showDone, 'yes')).toBeFalse();
    expect(readSetting(groupBy, 'gone')).toBe('department');
    expect(readSetting(columns, ['sponsor', 'gone'])).toEqual(['sponsor', 'department']);
    expect(readSetting(columns, undefined)).toEqual(['sponsor', 'department']);
    expect(readSetting(topN, 99)).toBe(5);
    expect(readSetting(columns, ['classification'])).toEqual(['classification']);
    expect(isValidSetting(topN, 5)).toBeTrue();
    expect(isValidSetting(showDone, true)).withContext('isValidSetting is for whole numbers').toBeFalse();
  });

  it('writes values as words', () => {
    expect(settingText(topN, 12)).toBe('12');
    expect(settingText(showDone, true)).toBe('On');
    expect(settingText(showDone, false)).toBe('Off');
    expect(settingText(groupBy, 'sponsor')).toBe('Sponsor <office>');
    expect(settingText(columns, ['classification', 'department'])).toBe('Classification, Department');
  });

  it('the typed readers refuse a setting of another type (a programming error)', () => {
    expect(settingValue('actions.recent', { topN: 12 }, 'topN')).toBe(12);
    expect(() => settingBool('actions.recent', {}, 'topN')).toThrowError(/is not a switch/);
    expect(() => settingChoice('actions.recent', {}, 'topN')).toThrowError(/is not a choice/);
    expect(() => settingChoices('actions.recent', {}, 'topN')).toThrowError(/is not a multiple choice/);
    expect(() => settingValue('actions.recent', {}, 'nothing')).toThrowError(/has no setting "nothing"/);
  });
});
