import { ChangeDetectionStrategy, Component } from '@angular/core';

/**
 * DEMO-1: the mark of the demo run — drawn on every page (also the sign-in page and on
 * paper) while the app is built with the "demo" configuration, so the demo can never be
 * taken for the live system. Fixed colours: the same in both themes (dark text on amber,
 * 9.6:1).
 */
@Component({
  selector: 'app-demo-banner',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="demo-banner" role="note" aria-label="Demo system">
      <strong>DEMO</strong>
      <span class="demo-banner__text">Demo data — not the live system. Nothing is sent.</span>
    </div>
  `,
  styles: `
    .demo-banner {
      position: fixed;
      top: 0;
      left: 50%;
      transform: translateX(-50%);
      z-index: 2000;
      display: flex;
      align-items: center;
      gap: 0.5rem;
      padding: 0.15rem 0.85rem;
      border-radius: 0 0 0.5rem 0.5rem;
      background: #f59e0b;
      color: #1f1300;
      font-size: 0.75rem;
      line-height: 1.4;
      box-shadow: 0 2px 6px rgba(0, 0, 0, 0.25);
      pointer-events: none;
      white-space: nowrap;
    }
    .demo-banner strong {
      letter-spacing: 0.12em;
    }
    @media (max-width: 575.98px) {
      .demo-banner__text {
        display: none;
      }
    }
    @media print {
      .demo-banner {
        box-shadow: none;
        border: 1px solid #1f1300;
        print-color-adjust: exact;
        -webkit-print-color-adjust: exact;
      }
    }
  `,
})
export class DemoBannerComponent {}
