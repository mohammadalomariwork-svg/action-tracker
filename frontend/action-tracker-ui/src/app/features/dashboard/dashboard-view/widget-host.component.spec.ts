import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';

import { DashboardViewWidget, WidgetKey, WidgetWorkspaceFilter } from '../../../models/dashboard-widget.model';
import { WidgetDrill } from '../shared/drilldown.model';
import { WIDGET_REGISTRY } from '../widgets/widget-registry';
import { WIDGET_DATA } from '../widgets/testing/widget-test-data';
import { WidgetHostComponent } from './widget-host.component';

// WO-2026-11 D-3: one stored widget on a dashboard.
describe('WidgetHostComponent', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
  });

  function host(widgetKey: WidgetKey, over: Partial<DashboardViewWidget> = {}): ComponentFixture<WidgetHostComponent> {
    const f = TestBed.createComponent(WidgetHostComponent);
    f.componentRef.setInput('widget', { id: 'W9', widgetKey, title: 'Catalogue title', takesYear: false, colSpan: 1, sortOrder: 1, settings: {}, workspaceFilter: 'follows', ...over });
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

    const got: WidgetDrill[] = [];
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

  it('a key the client does not know yet shows its title and the server\'s note', () => {
    const f = host('staff.not-built-here' as WidgetKey);
    f.componentRef.setInput('note', 'Coming later.');
    f.detectChanges();
    expect(titles(f)).toEqual(['Catalogue title']);
    expect(f.nativeElement.querySelector('.panel-empty').textContent.trim()).toBe('Coming later.');
  });

  describe('WO-2026-15 DB-1: how it follows a chosen workspace', () => {
    const notes = (f: ComponentFixture<unknown>) =>
      [...(f.nativeElement as HTMLElement).querySelectorAll('.dp__note, .wh__note')].map(t => t.textContent!.trim());
    function shown(key: WidgetKey, workspaceFilter: WidgetWorkspaceFilter, over: Partial<DashboardViewWidget> = {}) {
      const f = host(key, { workspaceFilter, ...over });
      f.componentRef.setInput('workspaceFilterShown', true);
      f.detectChanges();
      return f;
    }

    it('says so once on every kind of widget that does not follow — in its panel, or above a row of figures', () => {
      for (const [key, registration] of WIDGET_REGISTRY) {
        const f = shown(key, 'none');
        expect(notes(f)).withContext(key).toEqual(['Not filtered by workspace']);
        const where = registration.statRow ? '.wh__note' : 'app-dash-panel .dp__note';
        expect(f.nativeElement.querySelector(where)).withContext(key).not.toBeNull();
        expect(notes(shown(key, 'partly'))).withContext(key).toEqual(['Only project figures are filtered by workspace']);
      }
    });

    it('WO-2026-12 W-1: a portfolio widget says the workspace chosen is the office', () => {
      for (const key of [...WIDGET_REGISTRY.keys()].filter(k => k.startsWith('portfolio.') || k.startsWith('office.'))) {
        expect(notes(shown(key, 'office'))).withContext(key)
          .toEqual(["The workspace chosen is the office: its departments' workspaces count too"]);
      }
    });

    it('says nothing when it follows, or when the page has no workspace to choose', () => {
      for (const key of WIDGET_REGISTRY.keys()) {
        expect(notes(shown(key, 'follows'))).withContext(key).toEqual([]);
        expect(notes(host(key, { workspaceFilter: 'none' }))).withContext(key).toEqual([]);
      }
    });

    it('a row of figures keeps an administrator\'s title above the note; a key the client does not know says it too', () => {
      const f = shown('strategy.stats', 'partly', { customTitle: 'Plan at a glance' });
      expect([...f.nativeElement.querySelectorAll('.wh__title, .wh__note')].map((e: Element) => e.className))
        .toEqual(['wh__title', 'wh__note']);
      expect(notes(shown('staff.not-built-here' as WidgetKey, 'none'))).toEqual(['Not filtered by workspace']);
    });
  });
});
