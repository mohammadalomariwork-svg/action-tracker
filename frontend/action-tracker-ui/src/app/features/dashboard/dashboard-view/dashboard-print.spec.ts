import { TestBed } from '@angular/core/testing';
import { Chart } from 'chart.js';

import { ThemeService } from '../../../services/theme.service';
import { DashboardPrint, printRules } from './dashboard-print';

describe('DashboardPrint (WO-2026-12 F-8)', () => {
  let theme: ThemeService;
  let print: DashboardPrint;
  let savedStorage: string | null;
  let savedAttr: string | null;
  /** The theme each fake chart was drawn in, in order. */
  let drawnIn: string[];
  const shown = () => document.documentElement.getAttribute('data-theme');
  const styles = () => document.head.querySelectorAll('style[data-dashboard-print]');

  beforeEach(() => {
    savedStorage = localStorage.getItem('ku-theme');
    savedAttr = shown();
    TestBed.configureTestingModule({ providers: [DashboardPrint] });
    theme = TestBed.inject(ThemeService);
    theme.setTheme('dark');
    print = TestBed.inject(DashboardPrint);
    drawnIn = [];
    (Chart.instances as Record<string, unknown>)['f8-print-spec'] = {
      stop: () => drawnIn.push(`stop:${shown()}`),
      update: (mode: string) => drawnIn.push(`${mode}:${shown()}`),
    };
  });

  afterEach(() => {
    delete (Chart.instances as Record<string, unknown>)['f8-print-spec'];
    print.ngOnDestroy();
    if (savedStorage === null) localStorage.removeItem('ku-theme'); else localStorage.setItem('ku-theme', savedStorage);
    if (savedAttr === null) document.documentElement.removeAttribute('data-theme');
    else document.documentElement.setAttribute('data-theme', savedAttr);
  });

  it('adds the print rules while a dashboard is open: the paper, the app around it left out, blocks kept whole', () => {
    expect(styles().length).toBe(1);
    const css = styles()[0].textContent!;
    expect(css).toContain('@page { size: A4 landscape; margin: 10mm; }');
    expect(css).toMatch(/app-header, app-footer[^{]*\{ display: none !important; \}/);
    expect(css).toContain('break-inside: avoid');
    print.setPaper('a3Landscape');
    expect(styles()[0].textContent).toBe(printRules('a3Landscape'));
    expect(styles()[0].textContent).toContain('size: A3 landscape');
  });

  it('a chart keeps its screen size in print, so it is centred in its box: a doughnut stays under its centre figure', () => {
    // The print rules as they apply on paper (media "print" → "all"), on a doughnut box wider than its canvas — what an
    // A3 page makes of a chart drawn for the screen — and on a bar-chart box narrower than its canvas (A4).
    const style = document.createElement('style');
    style.textContent = printRules('a4Landscape').replace('@media print', '@media all');
    const host = document.createElement('app-dashboard-view');
    host.innerHTML = `<div class="donut__chart" style="position: relative; width: 600px; height: 210px">
        <canvas width="300" height="210" style="width: 300px; height: 210px"></canvas>
        <div class="donut__center" style="position: absolute; inset: 0"></div></div>
      <div class="chart-box" style="width: 200px; height: 240px"><canvas width="400" height="240" style="width: 400px; height: 240px"></canvas></div>`;
    document.head.appendChild(style);
    document.body.appendChild(host);
    try {
      const [ring, bars] = [...host.querySelectorAll('canvas')].map(c => c.getBoundingClientRect());
      const [donut, box] = [host.querySelector('.donut__chart')!, host.querySelector('.chart-box')!].map(e => e.getBoundingClientRect());
      expect(ring.left + ring.width / 2).withContext('the ring under the figure').toBeCloseTo(donut.left + donut.width / 2, 0);
      expect(ring.top + ring.height / 2).toBeCloseTo(donut.top + donut.height / 2, 0);
      expect(bars.width).withContext('scaled to its box').toBeCloseTo(200, 0);
      expect(bars.height).withContext('in proportion').toBeCloseTo(120, 0);
      expect(bars.top + bars.height / 2).withContext('centred in its box').toBeCloseTo(box.top + box.height / 2, 0);
    } finally {
      host.remove();
      style.remove();
    }
  });

  it('the browser\'s own Print (beforeprint): light colours, every chart drawn again at once, the choice not saved', () => {
    window.dispatchEvent(new Event('beforeprint'));
    expect(shown()).toBe('light');
    expect(theme.currentTheme$.value).toBe('light');
    expect(localStorage.getItem('ku-theme')).withContext('the user\'s choice stays dark').toBe('dark');
    expect(drawnIn).toEqual(['stop:light', 'none:light']);

    window.dispatchEvent(new Event('afterprint'));
    expect(shown()).toBe('dark');
    expect(theme.currentTheme$.value).toBe('dark');
    expect(drawnIn).toEqual(['stop:light', 'none:light', 'stop:dark', 'none:dark']);
  });

  it('each signal is harmless after another: two beforeprints, one afterprint; an afterprint alone changes nothing', () => {
    window.dispatchEvent(new Event('afterprint'));
    expect(drawnIn).toEqual([]);
    window.dispatchEvent(new Event('beforeprint'));
    window.dispatchEvent(new Event('beforeprint'));
    expect(drawnIn.length).toBe(2);
    window.dispatchEvent(new Event('afterprint'));
    window.dispatchEvent(new Event('afterprint'));
    expect(shown()).toBe('dark');
    expect(drawnIn.length).toBe(4);
  });

  it('the Print button: light while the browser prints, the chosen theme after', () => {
    let during: string | null = null;
    spyOn(window, 'print').and.callFake(() => { during = shown(); });
    print.print();
    expect(window.print).toHaveBeenCalledTimes(1);
    expect(during as string | null).toBe('light');
    expect(shown()).toBe('dark');
    expect(localStorage.getItem('ku-theme')).toBe('dark');
  });

  it('a light theme stays light, and the user\'s choice made during printing is not lost', () => {
    theme.setTheme('light');
    window.dispatchEvent(new Event('beforeprint'));
    expect(shown()).toBe('light');
    window.dispatchEvent(new Event('afterprint'));
    expect(shown()).toBe('light');
    expect(localStorage.getItem('ku-theme')).toBe('light');
  });

  for (const key of [{ ctrlKey: true }, { metaKey: true }]) {
    it(`${key.ctrlKey ? 'Ctrl' : '⌘'} + P prints through the same path, instead of the browser's own`, () => {
      let during: string | null = null;
      spyOn(window, 'print').and.callFake(() => { during = shown(); });
      const event = new KeyboardEvent('keydown', { key: 'p', ...key, cancelable: true });
      window.dispatchEvent(event);
      expect(event.defaultPrevented).toBeTrue();
      expect(window.print).toHaveBeenCalledTimes(1);
      expect(during as string | null).toBe('light');
      expect(shown()).toBe('dark');
    });
  }

  it('other keys are left alone (Ctrl + Shift + P, Ctrl + Alt + P, P)', () => {
    spyOn(window, 'print');
    for (const init of [{ key: 'P', ctrlKey: true, shiftKey: true }, { key: 'p', ctrlKey: true, altKey: true }, { key: 'p' }]) {
      const event = new KeyboardEvent('keydown', { ...init, cancelable: true });
      window.dispatchEvent(event);
      expect(event.defaultPrevented).toBeFalse();
    }
    expect(window.print).not.toHaveBeenCalled();
  });

  it('a browser without beforeprint: the print media query switches too', () => {
    print.ngOnDestroy();
    TestBed.resetTestingModule();
    const listeners: ((e: MediaQueryListEvent) => void)[] = [];
    const mql = { matches: false, addEventListener: (_: string, fn: (e: MediaQueryListEvent) => void) => listeners.push(fn), removeEventListener: () => {} };
    const real = window.matchMedia.bind(window);
    spyOn(window, 'matchMedia').and.callFake((q: string) => q === 'print' ? mql as unknown as MediaQueryList : real(q));
    TestBed.configureTestingModule({ providers: [DashboardPrint] });
    TestBed.inject(ThemeService).setTheme('dark');
    print = TestBed.inject(DashboardPrint);
    expect(listeners.length).toBe(1);
    listeners[0]({ matches: true } as MediaQueryListEvent);
    expect(shown()).toBe('light');
    listeners[0]({ matches: false } as MediaQueryListEvent);
    expect(shown()).toBe('dark');
  });

  it('leaving the dashboard removes the rules and the listeners, and gives the theme back', () => {
    window.dispatchEvent(new Event('beforeprint'));
    print.ngOnDestroy();
    expect(styles().length).toBe(0);
    expect(shown()).toBe('dark');
    window.dispatchEvent(new Event('beforeprint'));
    expect(shown()).withContext('no listener left').toBe('dark');
    spyOn(window, 'print');
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'p', ctrlKey: true, cancelable: true }));
    expect(window.print).not.toHaveBeenCalled();
  });
});
