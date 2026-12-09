import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { ProjectDecisionWidgetRow, ProjectDecisionsWidgetData } from '../../../../models/project-widget.model';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import { DecideDialogComponent } from '../../../../shared/components/decide-dialog/decide-dialog.component';
import { showErrorHere } from '../../../../core/http/server-reason';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RowDrill } from '../../shared/drilldown.model';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { decisionDrillRow } from '../drill-rows';
import { PortfolioMessageComponent, isReady, plural } from '../portfolio/portfolio-parts';
import { ProjectWidgetActions, projectSentence, projectShown, projectSubtitle } from './project-parts';

/**
 * `project.decisions` (WO-2026-12 W-3) — the project's pending decisions (F-3), oldest first: raised when, the impact if
 * late, needed by; old and overdue ones marked (the server's `DecisionRules`). Without a project in the context, every
 * pending decision of the office's projects with a RAG, with the project. "Only mine" keeps the caller's. A decision
 * opens the project's Decisions view; Decide is offered where the server's `canDecide` says so (and Projects.View, the
 * route's policy) and opens the shared Decide dialog (created on first use); after it the widget reloads its own data.
 */
@Component({
  selector: 'app-project-decisions-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, HasPermissionDirective, DashPanelComponent, WidgetStatusComponent,
    PortfolioMessageComponent, DecideDialogComponent],
  template: `
    <app-dash-panel [title]="title()" [subtitle]="subtitle()" icon="bi bi-signpost-split">
      @if (data(); as d) {
        @if (listed() && d.total > shown().length) {
          <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openAll()">View all {{ d.total }}</button>
        }
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Decisions could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!listed()) {
          <app-portfolio-message [text]="sentence()" />
        } @else if (d.decisions.length === 0) {
          <p class="panel-empty">{{ d.onlyMine ? 'No pending decision is yours.' : 'No decision is pending.' }}</p>
        } @else {
          @if (decideError(); as e) { <p class="pw-bad" role="alert">{{ e }}</p> }
          <ul class="pw-list">
            @for (x of shown(); track x.id) {
              <li>
                <div class="pw-row-head">
                  <span class="pw-code">{{ x.code }}</span>
                  <a class="row-btn" [routerLink]="['/projects', x.projectId]" [queryParams]="{ view: 'decisions' }">{{ x.title }}</a>
                  @if (x.isOverdue) { <span class="chip chip--bad">Overdue</span> }
                  @if (x.isOld) { <span class="chip chip--warn">Older than {{ d.decisionOldAfterDays }} days</span> }
                  @if (x.isMine) { <span class="chip chip--brand">Yours</span> }
                </div>
                <p class="pw-meta">
                  @if (d.acrossPortfolio) { <span>{{ x.projectCode }} {{ x.projectName }}</span> }
                  <span>Raised {{ x.raisedAt | date:'MMM d':'UTC' }} · {{ plural(x.daysPending, 'day') }} pending</span>
                  @if (x.neededByDate) {
                    <span [class.pw-bad]="x.isOverdue">Needed by {{ x.neededByDate | date:'MMM d, y':'UTC' }}</span>
                  }
                  <span>Owner {{ x.ownerName }}</span>
                </p>
                @if (x.impactIfLate) { <p class="pw-text"><span class="pw-label">Impact if late</span> {{ x.impactIfLate }}</p> }
                @if (x.canDecide) {
                  <div class="pw-actions">
                    <button *appHasPermission="'Projects'; action: 'View'" type="button" class="btn btn-sm btn-primary"
                            [disabled]="opening() === x.id" (click)="decide(x, $event)"
                            [attr.aria-label]="'Decide ' + x.code + ': ' + x.title">
                      {{ opening() === x.id ? 'Opening…' : 'Decide' }}
                    </button>
                  </div>
                }
              </li>
            }
          </ul>
        }
      }
    </app-dash-panel>
    @if (dialogWanted()) {
      <app-decide-dialog #decideDialog (decided)="afterDecide()" (refused)="retry.emit()" />
    }
  `,
  styleUrl: './project-widget.scss',
})
export class ProjectDecisionsWidgetComponent extends DashboardWidget<ProjectDecisionsWidgetData> {
  readonly key: WidgetKey = 'project.decisions';
  private readonly actions = inject(ProjectWidgetActions);
  /** The shared Decide dialog, created the first time Decide is pressed (it brings the toasts with it). */
  private readonly dialog = viewChild<DecideDialogComponent>('decideDialog');
  readonly dialogWanted = signal(false);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  readonly plural = plural;

  /** A project shown, or — without one — the office's list (the one widget with figures before a project is chosen). */
  readonly listed = computed(() => {
    const d = this.data();
    return projectShown(d) || (isReady(d) && !!d?.acrossPortfolio);
  });
  readonly sentence = computed(() => projectSentence(this.data()));
  readonly topN  = computed(() => this.setting('topN'));
  readonly shown = computed(() => (this.data()?.decisions ?? []).slice(0, this.topN()));
  readonly title = computed(() => this.data()?.onlyMine ? 'My pending decisions' : 'Pending decisions');
  readonly subtitle = computed(() => {
    const d = this.data();
    if (!d || !this.listed()) return '';
    const head = d.acrossPortfolio ? `Every project of ${d.officeTitle ?? 'the office'}` : projectSubtitle(d);
    return `${head} · ${d.total} pending · ${d.old} old · ${d.overdue} overdue`;
  });

  readonly opening = signal<string | null>(null);
  readonly decideError = signal<string | null>(null);

  /** Loads the decision as the dialog shows it, then opens the dialog; a refusal is said here. */
  decide(x: ProjectDecisionWidgetRow, event: Event): void {
    const trigger = event.currentTarget as HTMLElement | null;
    this.opening.set(x.id);
    this.decideError.set(null);
    this.actions.decision(x.projectId, x.id).subscribe({
      next: r => {
        this.opening.set(null);
        const decision = r?.data;
        if (!decision) return;
        this.dialogWanted.set(true);
        afterNextRender(() => this.dialog()?.open(decision, trigger), { injector: this.injector });
      },
      error: err => {
        this.opening.set(null);
        this.decideError.set(showErrorHere(err) ?? `${x.code} could not be opened.`);
      },
    });
  }

  /** Decided: the widget reloads its rows (the decision leaves the list) and focus goes to the panel's heading. */
  afterDecide(): void {
    this.retry.emit();
    afterNextRender(() => {
      const heading = this.host.nativeElement.querySelector<HTMLElement>('h2');
      if (!heading) return;
      heading.setAttribute('tabindex', '-1');
      heading.focus();
    }, { injector: this.injector });
  }

  openAll(): void {
    const d = this.data();
    if (!d) return;
    const drill: RowDrill = {
      kind: 'rows', title: this.title(), subtitle: this.subtitle(),
      rows: d.decisions.map(x => ({
        ...decisionDrillRow(x),
        badge: x.isOverdue ? 'Overdue' : x.isOld ? 'Old' : 'Pending',
        badgeTone: x.isOverdue ? 'bad' : 'warn',
        meta: `${plural(x.daysPending, 'day')} pending`,
        metaTone: 'neutral',
      })),
      emptyText: 'No decision is pending.',
    };
    this.open(drill);
  }
}
