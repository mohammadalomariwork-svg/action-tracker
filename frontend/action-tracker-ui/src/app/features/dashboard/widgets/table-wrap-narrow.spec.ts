import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';

import { WidgetKey, WidgetState } from '../../../models/dashboard-widget.model';
import { DashboardWidget } from './dashboard-widget';
import { WIDGET_REGISTRY } from './widget-registry';
import { w1 } from '../../../shared/testing/w1-fixtures';
import { w2 } from '../../../shared/testing/w2-fixtures';
import { w3 } from '../../../shared/testing/w3-fixtures';

// WO-2026-12 W-6 (found by the live pass at 375 px): a dashboard table scrolls inside `.dash-table-wrap`, and the
// visually hidden text in its cells (absolutely positioned — the RAG mix, Actions done / plan, variance) must stay
// inside that scroll box. Without `position: relative` on the wrapper it escaped, and Portfolio overview and Department
// view were 434 / 812 px wide on a 375 px screen.

type AnyWidget = DashboardWidget<unknown>;

describe('Dashboard tables on a narrow screen (WO-2026-12 W-6)', () => {
  let box: HTMLDivElement;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    box = document.createElement('div');
    box.style.cssText = 'position: relative; width: 375px; overflow: auto;';
    document.body.appendChild(box);
  });
  afterEach(() => box.remove());

  const cases: [WidgetKey, () => unknown][] = [
    ['portfolio.project-table', () => w2().tableAllColumns],
    ['portfolio.department-health', () => w1().departmentHealth],
    ['portfolio.type-split', () => w1().typeSplit],
    ['office.actions-by-department', () => w1().officeActions],
    ['portfolio.attention', () => w1().attention],
    ['portfolio.upcoming-gates', () => w1().gates],
    ['project.milestones', () => w3().milestones],
  ];

  for (const [key, data] of cases) {
    it(`${key}: its table's text stays inside the table's scroll box, nothing runs past 375 px`, () => {
      const f = TestBed.createComponent(WIDGET_REGISTRY.get(key)!.component) as ComponentFixture<AnyWidget>;
      box.appendChild(f.nativeElement);
      f.componentRef.setInput('state', { data: data(), loading: false, failed: false } as WidgetState<unknown>);
      f.componentRef.setInput('settings', {});
      f.detectChanges();

      expect(box.querySelectorAll('.dash-table-wrap').length).withContext('a table is drawn').toBeGreaterThan(0);
      const escaped = [...box.querySelectorAll<HTMLElement>('.dash-table-wrap *')]
        .filter(e => getComputedStyle(e).position === 'absolute')
        .filter(e => !e.closest('.dash-table-wrap')!.contains(e.offsetParent));
      expect(escaped.length).withContext('absolutely positioned text outside its scroll box').toBe(0);
      expect(box.scrollWidth).withContext('the width the widget needs').toBeLessThanOrEqual(375);
    });
  }
});
