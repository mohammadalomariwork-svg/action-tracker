import { ApplicationRef, DOCUMENT, Injectable, OnDestroy, inject } from '@angular/core';
import { Chart } from 'chart.js';

import { DashboardPaperSizeName } from '../../../models/dashboard-widget.model';
import { ThemeService } from '../../../services/theme.service';

/** The page box of each paper size (CSS `@page size`). */
export const PAPER: Record<DashboardPaperSizeName, string> = { a4Landscape: 'A4 landscape', a3Landscape: 'A3 landscape' };

/**
 * The page's print rules, present only while a dashboard is open (WO-2026-12 F-8, Q11): the paper, the app's
 * header, footer, drawers and toasts left out, and the dashboard's blocks kept whole. A chart keeps the size it was
 * drawn at for the screen (Chart.js resizes only on screen), so its canvas is scaled down to its box on a narrower
 * page and centred in its box on a wider one — a doughnut stays under the figure in its hole.
 */
export function printRules(paper: DashboardPaperSizeName): string {
  return `@page { size: ${PAPER[paper]}; margin: 10mm; }
@media print {
  app-header, app-footer, app-loading-bar, .bg, .nav-overlay, .toast-container, #toast-container,
  app-new-action-drawer, app-drilldown-panel, .offcanvas, .offcanvas-backdrop, .modal, .modal-backdrop { display: none !important; }
  .wrap, .ct, main { margin: 0 !important; padding: 0 !important; max-width: none !important; }
  app-dashboard-view .chart-box, app-dashboard-view .donut__chart { display: flex; align-items: center; justify-content: center; }
  app-dashboard-view canvas { max-width: 100% !important; height: auto !important; }
  app-dashboard-view .dp, app-dashboard-view .dash-state, app-dashboard-view app-dash-stat,
  app-dashboard-view .dash-full, app-dashboard-view .dash-grid > * { break-inside: avoid; page-break-inside: avoid; }
}`;
}

/**
 * Prints the open dashboard in light colours whatever the user's theme (WO-2026-12 F-8; the dark-theme print defect
 * of status.md §21 must not repeat here). The canvas charts take their colours when drawn, so print CSS alone cannot
 * make them light: before printing, the light theme is shown **without saving it**, Angular runs once so every chart
 * gets its light options, and each chart is drawn again at once (no animation); afterwards the user's theme comes back
 * the same way.
 *
 * Covered: the page's Print button and Ctrl / ⌘ + P (both run {@link print}), and the browser's own Print menu
 * through the `beforeprint` / `afterprint` events — with `matchMedia('print')` as a second signal for a browser that
 * lacks them. Each signal is harmless when another has already switched.
 */
@Injectable()
export class DashboardPrint implements OnDestroy {
  private readonly theme = inject(ThemeService);
  private readonly appRef = inject(ApplicationRef);
  private readonly doc = inject(DOCUMENT);

  private readonly style: HTMLStyleElement;
  private readonly media: MediaQueryList | null;
  private printing = false;

  private readonly before = () => this.toLight();
  private readonly after  = () => this.toChosen();
  private readonly onMedia = (event: MediaQueryListEvent) => event.matches ? this.toLight() : this.toChosen();
  private readonly onKey = (event: KeyboardEvent) => {
    if ((event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && event.key.toLowerCase() === 'p') {
      event.preventDefault();
      this.print();
    }
  };

  constructor() {
    const win = this.doc.defaultView;
    this.style = this.doc.createElement('style');
    this.style.setAttribute('data-dashboard-print', '');
    this.style.textContent = printRules('a4Landscape');
    this.doc.head.appendChild(this.style);
    this.media = win?.matchMedia?.('print') ?? null;
    win?.addEventListener('beforeprint', this.before);
    win?.addEventListener('afterprint', this.after);
    win?.addEventListener('keydown', this.onKey);
    this.media?.addEventListener?.('change', this.onMedia);
  }

  /** The paper of the open dashboard. */
  setPaper(paper: DashboardPaperSizeName): void {
    this.style.textContent = printRules(paper);
  }

  /** The Print button and Ctrl / ⌘ + P. */
  print(): void {
    this.toLight();
    try {
      this.doc.defaultView?.print();
    } finally {
      // A browser that sends no `afterprint` (or prints without a dialog) gets its theme back here.
      if (!this.media?.matches) this.toChosen();
    }
  }

  ngOnDestroy(): void {
    const win = this.doc.defaultView;
    win?.removeEventListener('beforeprint', this.before);
    win?.removeEventListener('afterprint', this.after);
    win?.removeEventListener('keydown', this.onKey);
    this.media?.removeEventListener?.('change', this.onMedia);
    this.style.remove();
    this.toChosen();
  }

  private toLight(): void {
    if (this.printing) return;
    this.printing = true;
    this.theme.showWithoutSaving('light');
    this.redraw();
  }

  private toChosen(): void {
    if (!this.printing) return;
    this.printing = false;
    this.theme.showChosen();
    this.redraw();
  }

  /** Every chart takes its options for the theme now shown and is drawn at once. */
  private redraw(): void {
    try {
      this.appRef.tick();
    } catch {
      // Already inside a change detection run: the charts below are drawn with what it has set.
    }
    for (const chart of Object.values(Chart.instances)) {
      chart.stop();
      chart.update('none');
    }
  }
}
