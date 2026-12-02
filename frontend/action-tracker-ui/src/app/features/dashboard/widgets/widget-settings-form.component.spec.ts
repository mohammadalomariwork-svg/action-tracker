import { ComponentFixture, TestBed } from '@angular/core/testing';

import { WidgetSettingValues } from '../../../models/dashboard-widget.model';
import { WidgetSettingsFormComponent } from './widget-settings-form.component';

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
