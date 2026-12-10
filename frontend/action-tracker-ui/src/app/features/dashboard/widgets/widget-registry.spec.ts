import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';

import { DashboardWidget } from './dashboard-widget';
import { WIDGET_CATALOG, catalogEntry, settingField, settingProblem, settingValue } from './widget-catalog';
import { WIDGET_REGISTRY, widgetRegistration } from './widget-registry';

// WO-2026-11 D-2. widget-catalog.json is the client's copy of WidgetCatalog.cs; the backend
// test WidgetCatalogClientCopyTests keeps the two equal.
describe('Widget catalogue and registry (WO-2026-11 D-2)', () => {
  it('the catalogue copy holds the 59 keys once each, spans 1–3, defaults inside their range', () => {
    // 35 since D-5; WO-2026-12 W-1 added the six portfolio overview keys, W-2 the three department view keys, W-3 the seven project drill-down keys, W-5 the three roadmap keys.
    // WO-2026-12 W-4: the five office action tracker keys.
    expect(WIDGET_CATALOG.length).toBe(59);
    expect(new Set(WIDGET_CATALOG.map(e => e.key)).size).toBe(59);
    for (const e of WIDGET_CATALOG) {
      expect(e.defaultColSpan).withContext(e.key).toBeGreaterThanOrEqual(1);
      expect(e.defaultColSpan).withContext(e.key).toBeLessThanOrEqual(3);
      for (const s of e.settings) expect(settingProblem(s, s.default)).withContext(`${e.key}.${s.name}`).toBeNull();
    }
  });

  it('has a widget for every catalogue key (the three D-5 staff widgets too), in catalogue order', () => {
    expect([...WIDGET_REGISTRY.keys()]).toEqual(WIDGET_CATALOG.map(e => e.key));
    expect(WIDGET_REGISTRY.size).toBe(59);   // WO-2026-12 W-4, W-5
    for (const k of ['staff.on-time-ranking', 'staff.overdue-by-person', 'staff.scorecard'])
      expect(widgetRegistration(k)).withContext(k).not.toBeNull();
    expect(widgetRegistration('no.such-key')).toBeNull();
  });

  it('takes each widget\'s default span and settings form from the catalogue', () => {
    for (const [key, reg] of WIDGET_REGISTRY) {
      expect(reg.defaultColSpan).withContext(key).toBe(catalogEntry(key)!.defaultColSpan);
      expect(reg.settings).withContext(key).toEqual(catalogEntry(key)!.settings);
    }
  });

  it('each component is a widget that draws the key it is registered under', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    for (const [key, reg] of WIDGET_REGISTRY) {
      const f = TestBed.createComponent(reg.component);
      expect(f.componentInstance instanceof DashboardWidget).withContext(key).toBeTrue();
      expect(f.componentInstance.key).withContext(key).toBe(key);
      f.destroy();
    }
  });

  it('a setting takes its stored value when it is a whole number in range, else the default (as the server)', () => {
    expect(settingValue('actions.by-workspace', { topN: 12 }, 'topN')).toBe(12);
    expect(settingValue('actions.by-workspace', {}, 'topN')).toBe(8);
    expect(settingValue('actions.by-workspace', null, 'topN')).toBe(8);
    expect(settingValue('actions.by-workspace', { topN: 0 }, 'topN')).toBe(8);
    expect(settingValue('actions.by-workspace', { topN: 51 }, 'topN')).toBe(8);
    expect(settingValue('actions.by-workspace', { topN: 7.5 }, 'topN')).toBe(8);
    expect(settingValue('actions.created-vs-completed', { weeks: 26 }, 'weeks')).toBe(26);
    expect(settingValue('actions.created-vs-completed', { weeks: 3 }, 'weeks')).toBe(8);
    expect(() => settingField('actions.status', 'topN')).toThrowError(/no setting "topN"/);
  });
});
