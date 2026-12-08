import { ComponentFixture, TestBed } from '@angular/core/testing';

import { WidgetCatalogEntry, WidgetSettingValues } from '../../../models/dashboard-widget.model';
import { WidgetSettingsFormComponent } from './widget-settings-form.component';
import { WIDGET_SETTINGS_CATALOG } from './widget-catalog';
import { f6 } from '../../../shared/testing/f6-fixtures';

describe('WidgetSettingsFormComponent (WO-2026-11 D-2)', () => {
  let fixture: ComponentFixture<WidgetSettingsFormComponent>;
  let values: WidgetSettingValues[];
  let valid: boolean[];

  function make(key: string, value: WidgetSettingValues = {}): HTMLElement {
    fixture = TestBed.createComponent(WidgetSettingsFormComponent);
    fixture.componentRef.setInput('key', key);
    fixture.componentRef.setInput('value', value);
    values = []; valid = [];
    fixture.componentInstance.valueChange.subscribe(v => values.push(v));
    fixture.componentInstance.validChange.subscribe(v => valid.push(v));
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }
  function type(el: HTMLElement, text: string): void {
    const input = el.querySelector('input') as HTMLInputElement;
    input.value = text;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  it('draws one labelled field per setting with its range and default', () => {
    const el = make('actions.by-workspace');
    const input = el.querySelector('input') as HTMLInputElement;
    expect(el.querySelector('label')!.textContent!.trim()).toBe('Rows shown');
    expect(el.querySelector('label')!.getAttribute('for')).toBe(input.id);
    expect(input.min).toBe('1');
    expect(input.max).toBe('50');
    expect(input.placeholder).toBe('8');
    expect(el.textContent).toContain('1–50; empty uses the default (8).');
  });

  it('shows the stored value', () => {
    expect((make('actions.recent', { topN: 12 }).querySelector('input') as HTMLInputElement).value).toBe('12');
  });

  it('emits the settings to store for a valid value; an empty field is left out (the default applies)', () => {
    const el = make('actions.by-workspace');
    type(el, '20');
    expect(values.pop()).toEqual({ topN: 20 });
    type(el, '');
    expect(values.pop()).toEqual({});
    expect(valid).toEqual([true, true]);
  });

  it('refuses what the server refuses: out of range or not a whole number', () => {
    const el = make('actions.created-vs-completed');
    for (const bad of ['3', '27', '7.5']) {
      type(el, bad);
      expect(valid.pop()).withContext(bad).toBeFalse();
      expect(el.querySelector('.wsf-error')!.textContent).toContain('Weeks must be a whole number from 4 to 26.');
      expect(el.querySelector('input')!.getAttribute('aria-invalid')).toBe('true');
    }
    expect(values).toEqual([]);
  });

  it('says when a widget has no settings', () => {
    expect(make('actions.status').textContent).toContain('This widget has no settings.');
  });
});

// WO-2026-12 F-6 step 2: the switch, the choice and the multiple choice, drawn from a catalogue entry the API
// writes (generated from WidgetSettingDto.From) — no catalogue widget uses them yet, so the spec provides its own.
describe('WidgetSettingsFormComponent — setting types (WO-2026-12 F-6)', () => {
  let fixture: ComponentFixture<WidgetSettingsFormComponent>;
  let values: WidgetSettingValues[];
  let valid: boolean[];

  function make(value: WidgetSettingValues = {}): HTMLElement {
    TestBed.configureTestingModule({
      providers: [{ provide: WIDGET_SETTINGS_CATALOG, useValue: [f6().settingsEntry as unknown as WidgetCatalogEntry] }],
    });
    fixture = TestBed.createComponent(WidgetSettingsFormComponent);
    fixture.componentRef.setInput('key', 'test.f6-settings');
    fixture.componentRef.setInput('value', value);
    values = []; valid = [];
    fixture.componentInstance.valueChange.subscribe(v => values.push(v));
    fixture.componentInstance.validChange.subscribe(v => valid.push(v));
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  const sw = (el: HTMLElement) => el.querySelector<HTMLInputElement>('input[role="switch"]')!;
  const choice = (el: HTMLElement) => el.querySelector<HTMLSelectElement>('select')!;
  const box = (el: HTMLElement, value: string) => el.querySelector<HTMLInputElement>(`input[id$="columns-${value}"]`)!;
  const hint = (input: HTMLElement) => document.getElementById(input.getAttribute('aria-describedby')!)!.textContent!.replace(/\s+/g, ' ').trim();

  function click(input: HTMLInputElement): void {
    input.click();
    fixture.detectChanges();
  }

  function pick(el: HTMLElement, value: string): void {
    choice(el).value = value;
    choice(el).dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  it('draws each type with its label and default; the integer field as before', () => {
    const el = make();
    document.body.appendChild(el);
    try {
      expect(el.querySelector('input[type="number"]')).withContext('the whole number').not.toBeNull();
      expect(el.querySelector(`label[for="${sw(el).id}"]`)!.textContent!.trim()).toBe('Show completed projects');
      expect(sw(el).checked).toBeFalse();
      expect(hint(sw(el))).toBe('Uses the default (Off).');

      expect(el.querySelector(`label[for="${choice(el).id}"]`)!.textContent!.trim()).toBe('Group by');
      expect(Array.from(choice(el).options).map(o => o.textContent!.trim()))
        .toEqual(['Default (Department)', 'Department', 'Classification', 'Sponsor <office>']);
      expect(choice(el).value).toBe('');

      expect(el.querySelector('fieldset legend')!.textContent!.trim()).toBe('Columns');
      expect(['department', 'classification', 'sponsor'].map(v => box(el, v).checked)).toEqual([true, false, true]);
      expect(el.querySelector('fieldset .wsf-hint')!.textContent!.replace(/\s+/g, ' ').trim())
        .toBe('Uses the default (Sponsor <office>, Department).');
    } finally {
      el.remove();
    }
  });

  it('shows stored values; a stored value of the wrong type shows the default', () => {
    let el = make({ showDone: true, groupBy: 'sponsor', columns: ['classification'] });
    expect(sw(el).checked).toBeTrue();
    expect(choice(el).value).toBe('sponsor');
    expect(['department', 'classification', 'sponsor'].map(v => box(el, v).checked)).toEqual([false, true, false]);

    TestBed.resetTestingModule();
    el = make({ showDone: 'yes', groupBy: 'nobody', columns: ['sponsor', 'sponsor'] } as unknown as WidgetSettingValues);
    expect(sw(el).checked).toBeFalse();
    expect(choice(el).value).toBe('');
    expect(['department', 'classification', 'sponsor'].map(v => box(el, v).checked)).toEqual([true, false, true]);
  });

  it('a stored value of the wrong type is no choice: "Uses the default", and a later save leaves it out', () => {
    const el = make({ showDone: 'yes', groupBy: 'nobody', columns: ['sponsor', 'sponsor'] } as unknown as WidgetSettingValues);
    document.body.appendChild(el);
    try {
      expect(hint(sw(el))).toBe('Uses the default (Off).');
      expect(el.querySelector('.wsf-reset')).withContext('nothing to reset').toBeNull();
      expect(choice(el).options[0].selected).withContext('"Default (…)" is the one chosen').toBeTrue();

      const number = el.querySelector<HTMLInputElement>('input[type="number"]')!;
      number.value = '7';
      number.dispatchEvent(new Event('input'));
      fixture.detectChanges();
      expect(valid.pop()).toBeTrue();
      expect(values.pop()).withContext('only what is valid is stored').toEqual({ topN: 7 });
    } finally {
      el.remove();
    }
  });

  it('emits a switch once it is changed, and leaves it out again with "Use the default"', () => {
    const el = make();
    click(sw(el));
    expect(values.pop()).toEqual({ showDone: true });
    click(sw(el));
    expect(values.pop()).withContext('off is stored too, once chosen').toEqual({ showDone: false });

    el.querySelector<HTMLButtonElement>('.wsf-reset')!.click();
    fixture.detectChanges();
    expect(values.pop()).toEqual({});
    expect(valid.every(v => v)).toBeTrue();
  });

  it('emits the chosen option; the first entry leaves the setting out', () => {
    const el = make();
    pick(el, 'classification');
    expect(values.pop()).toEqual({ groupBy: 'classification' });
    pick(el, '');
    expect(values.pop()).toEqual({});
  });

  it('keeps a multiple choice in the order chosen; a newly ticked option goes last', () => {
    const el = make();
    click(box(el, 'classification'));
    expect(values.pop()).toEqual({ columns: ['sponsor', 'department', 'classification'] });
    click(box(el, 'sponsor'));
    expect(values.pop()).toEqual({ columns: ['department', 'classification'] });
    click(box(el, 'sponsor'));
    expect(values.pop()).toEqual({ columns: ['department', 'classification', 'sponsor'] });
  });

  it('refuses an empty multiple choice as the server does, and emits nothing until one is ticked again', () => {
    const el = make({ columns: ['department'] });
    click(box(el, 'department'));

    expect(valid.pop()).toBeFalse();
    expect(values).toEqual([]);
    expect(el.querySelector('.wsf-error')!.textContent!.trim()).toBe('Choose at least one: columns.');
    expect(box(el, 'department').getAttribute('aria-invalid')).toBe('true');

    click(box(el, 'sponsor'));
    expect(valid.pop()).toBeTrue();
    expect(values.pop()).toEqual({ columns: ['sponsor'] });
  });

  it('stores every field that holds a value together', () => {
    const el = make({ topN: 9 });
    click(sw(el));
    pick(el, 'sponsor');
    expect(values.pop()).toEqual({ topN: 9, showDone: true, groupBy: 'sponsor' });
  });
});
