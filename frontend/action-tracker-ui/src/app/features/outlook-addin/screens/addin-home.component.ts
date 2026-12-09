import { Component, ElementRef, Injector, OnInit, computed, inject, viewChild } from '@angular/core';
import { AddinSessionService } from '../services/addin-session.service';
import { focusHeading } from './focus-heading';

/**
 * WO-2026-13 O-3: the pane's home screen after sign-in — who is signed in and what they can do from an e-mail,
 * from `GET /api/outlook-addin/context` alone (each path only when the server says it leads somewhere). The e-mail
 * card, "Already in KUmmand Center" and the buttons come with O-4.
 */
@Component({
  selector: 'app-addin-home',
  standalone: true,
  template: `
    @if (session.context(); as ctx) {
      <section class="addin-screen" aria-labelledby="addin-home-title">
        <h1 #heading id="addin-home-title" tabindex="-1">KUmmand Center</h1>
        <div class="addin-card" id="addin-home-user">
          <strong>{{ ctx.user.name }}</strong><br />
          <span class="addin-muted">{{ ctx.user.email }}</span>
        </div>
        @if (paths().length) {
          <div class="addin-card" id="addin-home-paths">
            From an e-mail you can:
            <ul>
              @for (path of paths(); track path) { <li>{{ path }}</li> }
            </ul>
          </div>
        } @else {
          <p id="addin-home-nothing">
            Your account cannot create action items or projects in any workspace yet. Ask a workspace administrator to add
            you if you need to.
          </p>
        }
      </section>
    }
  `,
  styles: [`.addin-muted { color: var(--t2); }`],
})
export class AddinHomeComponent implements OnInit {
  protected readonly session = inject(AddinSessionService);
  private readonly injector = inject(Injector);
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');

  protected readonly paths = computed(() => {
    const ctx = this.session.context();
    if (!ctx) return [];
    return [
      ctx.canCreateActionItem ? 'Create an action item' : null,
      ctx.canAddToProject ? 'Add an action item to a project' : null,
      ctx.canCreateProject ? 'Create a project' : null,
    ].filter((p): p is string => p !== null);
  });

  ngOnInit(): void {
    focusHeading(this.heading, this.injector);
  }
}
