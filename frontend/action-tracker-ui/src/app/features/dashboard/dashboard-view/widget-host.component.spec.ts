import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';

import { DashboardViewWidget, WidgetKey } from '../../../models/dashboard-widget.model';
import { DrilldownRequest } from '../shared/drilldown.model';
import { WIDGET_REGISTRY, WIDGETS_BUILT_LATER } from '../widgets/widget-registry';
import { WIDGET_DATA } from '../widgets/testing/widget-test-data';
import { WidgetHostComponent } from './widget-host.component';

// WO-2026-11 D-3: one stored widget on a dashboard.
describe('WidgetHostComponent', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
  });

  function host(widgetKey: WidgetKey, over: Partial<DashboardViewWidget> = {}): ComponentFixture<WidgetHostComponent> {
    const f = TestBed.createComponent(WidgetHostComponent);
    f.componentRef.setInput('widget', { id: 'W9', widgetKey, title: 'Catalogue title', takesYear: false, colSpan: 1, sortOrder: 1, settings: {}, ...over });
    f.componentRef.setInput('dashboardId', 'D1');
    f.componentRef.setInput('state', { data: WIDGET_DATA[widgetKey], loading: false, failed: false });
    f.detectChanges();
    return f;
  }
  const titles = (f: ComponentFixture<unknown>) =>
    [...(f.nativeElement as HTMLElement).querySelectorAll('.dp__title, .wh__title')].map(t => t.textContent!.trim());

  it('draws the component registered for every key, under its own title', () => {
    for (const [key, registration] of WIDGET_REGISTRY) {
      const f = host(key);
      expect(titles(f).length).withContext(key).toBe(registration.statRow ? 0 : 1);
      expect(titles(f)).withContext(key).not.toContain('Catalogue title');
    }
  });

  it('an administrator\'s title replaces it — on a row of figures, which has none, it is a heading', () => {
    for (const key of WIDGET_REGISTRY.keys()) {
      expect(titles(host(key, { customTitle: 'Faculty view' }))).withContext(key).toEqual(['Faculty view']);
    }
  });

  it('passes on its settings and a later state, and the drill-down carries the stored widget', () => {
    const f = host('actions.by-workspace', { settings: { topN: 3 } });
    expect(f.nativeElement.querySelectorAll('.rb-row').length).toBe(3);

    const got: DrilldownRequest[] = [];
    f.componentInstance.drill.subscribe(r => got.push(r));
    f.nativeElement.querySelector('.rb-row').click();
    expect(got[0]).toEqual(jasmine.objectContaining({ kind: 'actions', widget: { dashboardId: 'D1', widgetId: 'W9' } }));

    let retried = 0;
    f.componentInstance.retry.subscribe(() => retried++);
    f.componentRef.setInput('state', { data: null, loading: false, failed: true });
    f.detectChanges();
    f.nativeElement.querySelector('app-widget-status button').click();
    expect(retried).toBe(1);
  });

  it('a key without a component yet shows its title and the server\'s note', () => {
    for (const key of WIDGETS_BUILT_LATER) {
      const f = host(key);
      f.componentRef.setInput('note', 'Coming later.');
      f.detectChanges();
      expect(titles(f)).toEqual(['Catalogue title']);
      expect(f.nativeElement.querySelector('.panel-empty').textContent.trim()).toBe('Coming later.');
    }
  });
});
