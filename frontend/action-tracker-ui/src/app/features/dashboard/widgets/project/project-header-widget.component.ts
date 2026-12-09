import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { ProjectHeaderButton, ProjectHeaderWidgetData } from '../../../../models/project-widget.model';
import { ProjectStatusUpdateService } from '../../../../services/project-status-update.service';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import { showErrorHere } from '../../../../core/http/server-reason';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RagBadgeComponent } from '../../shared/rag.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { PortfolioMessageComponent } from '../portfolio/portfolio-parts';
import { daysAgo, projectSentence, projectShown, workingDaysWords } from './project-parts';

/**
 * `project.header` (WO-2026-12 W-3) — the project's code, name, RAG, objective, baseline end and last status update
 * with "Stale: N days", and the buttons chosen in the `buttons` setting. AM-8: nothing the project page's header card
 * already shows (manager, sponsors, classifications, planned and actual dates) — "Open full project plan" leads there.
 *
 * Each button only where what it leads to is allowed (none ends in 403): Request status update with the server's
 * `canRequestStatusUpdate` and Projects.View (the route's policy); Assign action with `canManageItems` and
 * ActionItems.Create — it opens the project's List view, where project items are added (the dashboard's New Action
 * drawer creates standalone items only).
 */
@Component({
  selector: 'app-project-header-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, HasPermissionDirective, DashPanelComponent, RagBadgeComponent, WidgetStatusComponent,
    PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Project" icon="bi bi-kanban">
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="The project could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!shown()) {
          <app-portfolio-message [text]="sentence()" />
        } @else if (d.project; as p) {
          <div class="ph">
            <div class="ph__id">
              <h3 class="ph__name"><span class="pw-code">{{ p.code }}</span> {{ p.name }}</h3>
              <div class="ph__badges">
                @if (p.rag) { <app-rag-badge [rag]="p.rag" /> } @else { <span class="chip">No RAG</span> }
                <span class="chip">{{ p.statusLabel }}</span>
                @if (p.departmentName) { <span class="ph__dept">{{ p.departmentName }}</span> }
              </div>
            </div>

            <dl class="ph__facts">
              <div class="ph__fact">
                <dt>Strategic objective</dt>
                <dd>
                  @if (d.objectiveName) {
                    <span class="pw-code">{{ d.objectiveCode }}</span> {{ d.objectiveName }}
                  } @else { <span class="ph__none">None</span> }
                </dd>
              </div>
              <div class="ph__fact">
                <dt>Baseline end</dt>
                <dd>
                  @if (d.baselineEndDate) {
                    {{ d.baselineEndDate | date:'MMM d, y':'UTC' }}
                    @if (varianceWords(); as v) {
                      <small [class.pw-bad]="(d.varianceWorkingDays ?? 0) > 0">Forecast {{ v }}</small>
                    }
                  } @else { <span class="ph__none">No baseline yet</span> }
                </dd>
              </div>
              <div class="ph__fact">
                <dt>Last status update</dt>
                <dd>
                  @if (d.lastStatusUpdateAt) {
                    {{ d.lastReportDate ?? d.lastStatusUpdateAt | date:'MMM d, y':'UTC' }}
                    <small>{{ ago(d.daysSinceStatusUpdate) }}</small>
                  } @else { <span class="ph__none">None submitted</span> }
                  @if (d.isStale) {
                    <span class="chip chip--warn ph__stale"><i class="bi bi-hourglass-bottom" aria-hidden="true"></i>Stale: {{ d.staleDays }} days</span>
                  }
                </dd>
              </div>
            </dl>

            @if (requestNote(); as n) {
              <p class="ph__note" role="status" [class.ph__note--bad]="requestFailed()">{{ n }}</p>
            }

            <div class="pw-actions">
              @for (b of d.buttons; track b) {
                @switch (b) {
                  @case ('open') {
                    <a class="btn btn-sm btn-primary" [routerLink]="['/projects', p.id]"
                       [attr.aria-label]="'Open full project plan of ' + p.code">
                      <i class="bi bi-box-arrow-up-right" aria-hidden="true"></i> Open full project plan
                    </a>
                  }
                  @case ('request') {
                    @if (d.canRequestStatusUpdate) {
                      <button *appHasPermission="'Projects'; action: 'View'" type="button" class="btn btn-sm btn-outline-primary"
                              [disabled]="requesting() || requested()" (click)="request(p.id)">
                        <i class="bi bi-megaphone" aria-hidden="true"></i>
                        {{ requesting() ? 'Requesting…' : requested() ? 'Requested' : 'Request status update' }}
                      </button>
                    }
                  }
                  @case ('assign') {
                    @if (d.canManageItems) {
                      <a *appHasPermission="'ActionItems'; action: 'Create'" class="btn btn-sm btn-outline-primary"
                         [routerLink]="['/projects', p.id]" [queryParams]="{ view: 'list' }"
                         [attr.aria-label]="'Assign an action in ' + p.code">
                        <i class="bi bi-plus-lg" aria-hidden="true"></i> Assign action
                      </a>
                    }
                  }
                }
              }
            </div>
          </div>
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './project-widget.scss',
  styles: [`
    .ph { display: flex; flex-direction: column; gap: 12px; }
    .ph__id { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 6px 12px; }
    .ph__name { margin: 0; font-size: 16px; font-weight: 700; color: var(--t1); overflow-wrap: anywhere; }
    .ph__badges { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; }
    .ph__dept { font-size: 12.5px; color: var(--t2); }
    .ph__facts { display: grid; grid-template-columns: repeat(auto-fit, minmax(200px, 1fr)); gap: 10px 18px; margin: 0; }
    .ph__fact dt { font-size: 11px; font-weight: 700; text-transform: uppercase; letter-spacing: 0.05em; color: var(--t2); }
    .ph__fact dd { margin: 3px 0 0; font-size: 13px; color: var(--t1); overflow-wrap: anywhere; }
    .ph__fact small { display: block; margin-top: 2px; font-size: 12px; color: var(--t2); }
    .ph__none { color: var(--t2); }
    .ph__stale { margin-top: 4px; }
    .ph__note { margin: 0; font-size: 12.5px; color: var(--ok-on-tint); }
    .ph__note--bad { color: var(--err-on-tint); }
  `],
})
export class ProjectHeaderWidgetComponent extends DashboardWidget<ProjectHeaderWidgetData> {
  readonly key: WidgetKey = 'project.header';
  private readonly updates = inject(ProjectStatusUpdateService);

  readonly shown    = computed(() => projectShown(this.data()));
  readonly sentence = computed(() => projectSentence(this.data()));
  readonly varianceWords = computed(() => workingDaysWords(this.data()?.varianceWorkingDays, 'behind', 'ahead'));
  readonly ago = daysAgo;

  readonly requesting    = signal(false);
  readonly requested     = signal(false);
  readonly requestNote   = signal<string | null>(null);
  readonly requestFailed = signal(false);

  /** The buttons this viewer gets, in the setting's order (for specs; the template applies the permissions too). */
  readonly buttons = computed<ProjectHeaderButton[]>(() => this.data()?.buttons ?? []);

  /** F-2 "Request status update": once per project in 24 hours, whoever asks; the reason of a refusal is shown here. */
  request(projectId: string): void {
    if (this.requesting()) return;
    this.requesting.set(true);
    this.requestNote.set(null);
    this.requestFailed.set(false);
    this.updates.request(projectId).subscribe({
      next: () => {
        this.requesting.set(false);
        this.requested.set(true);
        this.requestNote.set('Status update requested from the project managers.');
      },
      error: err => {
        this.requesting.set(false);
        this.requestFailed.set(true);
        this.requestNote.set(showErrorHere(err) ?? 'The request could not be sent.');
      },
    });
  }
}
