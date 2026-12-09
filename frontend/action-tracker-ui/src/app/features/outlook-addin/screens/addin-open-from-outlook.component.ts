import { DOCUMENT } from '@angular/common';
import { Component, ElementRef, Injector, OnInit, inject, viewChild } from '@angular/core';
import { focusHeading } from './focus-heading';

/**
 * WO-2026-13 O-3: a production build opened outside Outlook (a plain browser tab, or a page framing it). Offers
 * nothing but a sentence and a link to the web app — there is nothing to click through a frame.
 */
@Component({
  selector: 'app-addin-open-from-outlook',
  standalone: true,
  template: `
    <section class="addin-screen" aria-labelledby="addin-open-title">
      <h1 #heading id="addin-open-title" tabindex="-1">Open this from Outlook</h1>
      <p>
        This page is the KUmmand Center add-in for Outlook. Open an e-mail in Outlook and choose KUmmand Center on the
        ribbon.
      </p>
      <a class="addin-link" id="addin-open-web-app" [href]="webAppUrl" target="_blank" rel="noopener">Go to KUmmand Center</a>
    </section>
  `,
})
export class AddinOpenFromOutlookComponent implements OnInit {
  protected readonly webAppUrl = new URL('.', inject(DOCUMENT).baseURI).href;
  private readonly injector = inject(Injector);
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');

  ngOnInit(): void {
    focusHeading(this.heading, this.injector);
  }
}
