import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { RouterLink } from '@angular/router';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { ProjectRisksIssuesData } from '../../../../models/project-widget.model';
import { RiskKindBadgeComponent } from '../../../../shared/components/risk-kind-badge/risk-kind-badge.component';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { ratingTone, riskDrillRow } from '../risks/risk-rows';
import { PortfolioMessageComponent } from '../portfolio/portfolio-parts';
import { projectSentence, projectShown, projectSubtitle } from './project-parts';

/**
 * `project.risks-issues` (WO-2026-12 W-3) — the project's highest-scored active risks and issues: kind, rating, owner,
 * mitigation. The `risks.top-open` source and order with the project's filter (no second ranking); the `kinds` setting
 * keeps risks, issues or both, `topN` rows show before "View all". A row opens the risk's page.
 */
@Component({
  selector: 'app-project-risks-issues-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent, RiskKindBadgeComponent],
  template: `
    <app-dash-panel [title]="title()" [subtitle]="subtitle()" icon="bi bi-exclamation-triangle">
      @if (data(); as d) {
        @if (shown() && d.total > rows().length) {
          <button panelActions type="button" class="btn btn-sm btn-outline-primary" (click)="openAll()">View all {{ d.total }}</button>
        }
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Risks could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!shown()) {
          <app-portfolio-message [text]="sentence()" />
        } @else if (d.rows.length === 0) {
          <p class="panel-empty">No active {{ kindWords() }}.</p>
        } @else {
          <ul class="pw-list">
            @for (r of rows(); track r.id) {
              <li>
                <div class="pw-row-head">
                  <app-risk-kind-badge [kind]="r.kind" />
                  <span [class]="'chip chip--' + tone(r.rating)">{{ r.ratingLabel }} · {{ r.score }}</span>
                  <a class="row-btn" [routerLink]="['/projects', r.projectId, 'risks', r.id]">{{ r.title }}</a>
                </div>
                <p class="pw-meta">
                  <span class="pw-code">{{ r.code }}</span>
                  <span>{{ r.statusLabel }}</span>
                  <span>{{ r.ownerName ? 'Owner ' + r.ownerName : 'No owner' }}</span>
                  @if (r.isOverdue) { <span class="pw-bad">Overdue</span> }
                </p>
                <p class="pw-text"><span class="pw-label">Mitigation</span> {{ r.mitigation ?? 'None recorded' }}</p>
              </li>
            }
          </ul>
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './project-widget.scss',
})
export class ProjectRisksIssuesWidgetComponent extends DashboardWidget<ProjectRisksIssuesData> {
  readonly key: WidgetKey = 'project.risks-issues';
  readonly tone = ratingTone;

  readonly shown    = computed(() => projectShown(this.data()));
  readonly sentence = computed(() => projectSentence(this.data()));
  readonly topN = computed(() => this.setting('topN'));
  readonly rows = computed(() => (this.data()?.rows ?? []).slice(0, this.topN()));

  /** "risks and issues", "risks" or "issues" — what the `kinds` setting keeps. */
  readonly kindWords = computed(() => {
    const kinds = this.data()?.kinds ?? ['Risk', 'Issue'];
    return kinds.length === 1 ? (kinds[0] === 'Issue' ? 'issues' : 'risks') : 'risks and issues';
  });
  readonly title = computed(() => `Top ${this.kindWords()}`);
  readonly subtitle = computed(() => {
    const d = this.data();
    if (!projectShown(d)) return '';
    return `${projectSubtitle(d)} · ${d.risks} risk${d.risks === 1 ? '' : 's'}, ${d.issues} issue${d.issues === 1 ? '' : 's'} active`;
  });

  openAll(): void {
    const d = this.data();
    if (!d) return;
    this.open({
      kind: 'rows', title: this.title(), subtitle: this.subtitle(),
      rows: d.rows.map(r => ({ ...riskDrillRow(r), title: `${r.kind}: ${r.title}` })),
      emptyText: `No active ${this.kindWords()}.`,
    });
  }
}
