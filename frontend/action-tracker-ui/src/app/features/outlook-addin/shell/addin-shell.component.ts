import { Component, ViewEncapsulation, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { AddinRouteLock } from '../services/addin-route-lock.service';
import { AddinSessionService } from '../services/addin-session.service';

/**
 * WO-2026-13 O-3: the task pane's frame — rendered without the web app's header and sidebar, for a pane 320–450 px
 * wide. The footer names the signed-in user and offers Sign out. Its styles (unencapsulated, all under `.addin-pane`
 * / `.addin-dialog`) are loaded with the pane's lazy chunk only.
 */
@Component({
  selector: 'app-addin-shell',
  standalone: true,
  imports: [RouterOutlet],
  templateUrl: './addin-shell.component.html',
  styleUrl: './addin-shell.component.scss',
  encapsulation: ViewEncapsulation.None,
})
export class AddinShellComponent {
  protected readonly session = inject(AddinSessionService);

  constructor() {
    inject(AddinRouteLock).start();
  }

  signOut(): void {
    this.session.signOut();
  }
}
