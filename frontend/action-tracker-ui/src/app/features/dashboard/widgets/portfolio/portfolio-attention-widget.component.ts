import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Router } from '@angular/router';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { PortfolioAttentionData, PortfolioAttentionRow } from '../../../../models/portfolio-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { RagBadgeComponent } from '../../shared/rag.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { portfolioProjectsDrill, varianceWords } from '../drill-rows';
import { PortfolioMessageComponent, isReady, readyNote } from './portfolio-parts';

const ISSUE_FROM: Record<string, string> = {
  update: 'From the last status update',
  risk: 'Top active risk or issue',
  rule: 'Why it is flagged',
};

/**
 * `portfolio.attention` (WO-2026-12 W-1) — the red (and, by the setting, amber) projects of the office, worst first:
 * the issue (the last submitted update's headline, else the top active risk or issue, else the rule in words) and the
 * ask (the oldest pending decision, else the update's ask). A project opens the project target, else its page; an ask
 * that is a decision opens the project's Decisions. Texts are shown as text only.
 */
@Component({
  selector: 'app-portfolio-attention-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, RagBadgeComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Projects needing attention" [subtitle]="subtitle()" icon="bi bi-exclamation-octagon">
      @if (viewAll(); as n) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openAll()">View all {{ n }}</button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Projects could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.rows.length === 0) {
          <p class="panel-empty">{{ d.includeAmber ? 'No project is red or amber.' : 'No project is red.' }}</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table">
              <caption class="visually-hidden">Projects needing attention, worst first</caption>
              <thead>
                <tr>
                  <th scope="col">Project</th>
                  @if (d.hasDepartments) { <th scope="col">Department</th> }
                  <th scope="col">Type</th>
                  <th scope="col">RAG</th>
                  <th scope="col">Issue</th>
                  <th scope="col">Ask</th>
                  <th scope="col" class="num">Variance (WD)</th>
                </tr>
              </thead>
              <tbody>
                @for (r of shown(); track r.project.id) {
                  <tr (click)="openProject(r)">
                    <th scope="row">
                      <div class="cell-title">
                        <button type="button" class="row-btn" (click)="openProject(r); $event.stopPropagation()">{{ r.project.name }}</button>
                        <small>{{ r.project.code }}@if (r.isStale) { · <span class="chip chip--warn">Stale update</span> }</small>
                      </div>
                    </th>
                    @if (d.hasDepartments) { <td>{{ r.project.departmentName ?? '—' }}</td> }
                    <td>{{ r.project.typeLabel }}</td>
                    <td><app-rag-badge [rag]="r.project.rag" /></td>
                    <td class="cell-text">
                      @if (r.issue) { {{ r.issue }} <small>{{ issueFrom(r) }}</small> } @else { — }
                    </td>
                    <td class="cell-text">
                      @if (r.ask) {
                        @if (r.askSource === 'decision') {
                          <button type="button" class="row-btn" (click)="openAsk(r); $event.stopPropagation()">{{ r.ask }}</button>
                          <small>Pending decision</small>
                        } @else {
                          {{ r.ask }} <small>From the last status update</small>
                        }
                      } @else { — }
                    </td>
                    <td class="num" [attr.title]="varianceWords(r.project.varianceWorkingDays)">{{ variance(r) }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (note(); as n) { <app-portfolio-message [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './portfolio-table.scss',
})
export class PortfolioAttentionWidgetComponent extends DashboardWidget<PortfolioAttentionData> {
  readonly key: WidgetKey = 'portfolio.attention';
  private readonly router = inject(Router);
  readonly varianceWords = varianceWords;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  readonly topN  = computed(() => this.setting('topN'));
  readonly shown = computed(() => (this.data()?.rows ?? []).slice(0, this.topN()));
  /**
   * "View all N" when not every row is drawn; 0 = none. The button is the only element of its `@if` block, so it is
   * projected into the panel's header — inside a nested block Angular would draw it in the panel's body.
   */
  readonly viewAll = computed(() => {
    const d = this.data();
    return d && this.ready() && d.total > this.shown().length ? d.total : 0;
  });
  readonly subtitle = computed(() => this.data()?.includeAmber === false ? 'Red projects, worst first' : 'Red and amber projects, worst first');

  issueFrom(r: PortfolioAttentionRow): string {
    return ISSUE_FROM[r.issueSource ?? ''] ?? '';
  }

  /** Working days behind (+) or ahead (−) of the baseline; a dash without one. */
  variance(r: PortfolioAttentionRow): string {
    const v = r.project.varianceWorkingDays;
    return v == null ? '—' : v > 0 ? `+${v}` : String(v);
  }

  /** The project target with the project, else the project page (F-8). */
  openProject(r: PortfolioAttentionRow): void {
    this.open({ kind: 'dashboard', target: 'project', projectId: r.project.id, departmentId: r.project.departmentKey ?? undefined });
  }

  /** A pending decision: the project's Decisions view. */
  openAsk(r: PortfolioAttentionRow): void {
    this.router.navigate(['/projects', r.project.id], { queryParams: { view: 'decisions' } });
  }

  openAll(): void {
    const d = this.data();
    if (!d) return;
    this.open(portfolioProjectsDrill('Projects needing attention', this.subtitle(), d.rows.map(r => r.project)));   // the server's order
  }
}
