import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { DEMO_MODE } from '../environments/demo-mode';
import { DemoBannerComponent } from './shared/components/demo-banner/demo-banner.component';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, DemoBannerComponent],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  /** DEMO-1: true only in the demo build — the banner on every page and "DEMO — " in the tab. */
  protected readonly demoMode = DEMO_MODE;

  constructor() {
    if (this.demoMode && !document.title.startsWith('DEMO')) {
      document.title = `DEMO — ${document.title}`;
    }
  }
}
