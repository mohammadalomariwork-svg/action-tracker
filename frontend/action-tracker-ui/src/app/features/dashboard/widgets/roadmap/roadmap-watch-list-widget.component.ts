import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { RoadmapFinding, RoadmapWatchListData } from '../../../../models/roadmap-widget.model';
import { PortfolioMilestoneRef, PortfolioProjectRef } from '../../../../models/portfolio-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { portfolioMilestonesDrill } from '../drill-rows';
import { PortfolioMessageComponent, isReady, plural, readyNote } from '../portfolio/portfolio-parts';
import { FindingPart, RULE_LABEL, findingParts, findingText, monthName } from './roadmap-parts';
import { RoadmapScenarioBannerComponent } from './roadmap-scenario-banner.component';
import { RoadmapScenarioStore } from './roadmap-scenario.store';

interface Row {
  finding: RoadmapFinding;
  parts: FindingPart[];
  text: string;
}

/**
 * `roadmap.watch-list` (WO-2026-12 W-5) — what the roadmap's fixed rules (`RoadmapRules`: peak month, tight dependency, gate
 * cluster, department load, gate in a freeze; the `rules` setting) find from today to the end of the load table's months.
 * The server returns structured findings — rule, severity, days, figures and the records named — and this widget composes
 * each sentence from its rule's template (`findingParts`). High severity (a conflict, a gate in a freeze) first, each marked
 * by the word as well as the colour; the projects named open the project target, the milestones their list.
 *
 * WO-2026-12 W-7: while the roadmap's scenario is on, the findings are the scenario's (the page passes its answer), under
 * the banner "Scenario — not saved. Live plans are unchanged."
 */
@Component({
  selector: 'app-roadmap-watch-list-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent, RoadmapScenarioBannerComponent],
  template: `
    <app-dash-panel title="Roadmap watch-list" [subtitle]="subtitle()" icon="bi bi-binoculars">
      @if (scenarioOn()) {
        <app-roadmap-scenario-banner />
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="The watch-list could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.rules.length === 0) {
          <p class="panel-empty">No rule is switched on for this widget.</p>
        } @else if (rows().length === 0) {
          <p class="panel-empty">Nothing to watch: no rule found anything up to {{ horizon() }}.</p>
        } @else {
          <ul class="wl">
            @for (r of rows(); track $index) {
              <li class="wl__item" [class.wl__item--high]="r.finding.severity === 'high'">
                <span class="wl__head">
                  <span class="wl__sev" [class.wl__sev--high]="r.finding.severity === 'high'">{{ r.finding.severity === 'high' ? 'High' : 'Watch' }}</span><span class="visually-hidden">: </span>
                  <span class="wl__rule">{{ ruleLabel(r.finding.rule) }}</span>
                </span>
                <p class="wl__text">
                  @for (p of r.parts; track $index) {
                    @if (isProject(p)) {
                      <button type="button" class="row-btn" [attr.aria-label]="'Open ' + p.project.code + ' ' + p.project.name" (click)="openProject(p.project)">{{ p.project.code }} {{ p.project.name }}</button>
                    } @else if (isMilestones(p)) {
                      <button type="button" class="row-btn" (click)="openMilestones(r.finding, p.milestones, p.label)">{{ p.label }}</button>
                    } @else {
                      <span>{{ textOf(p) }}</span>
                    }
                  }
                </p>
              </li>
            }
          </ul>
          @if (d.total > rows().length) {
            <p class="panel-foot"><span>{{ rows().length }} of {{ plural(d.total, 'finding') }} shown, the most urgent first</span></p>
          }
        }
        @if (ready() && note(); as n) { <app-portfolio-message class="d-block mt-2" [text]="n" [note]="true" /> }
      }
    </app-dash-panel>
  `,
  styleUrls: ['../portfolio/portfolio-table.scss', './roadmap.scss'],
})
export class RoadmapWatchListWidgetComponent extends DashboardWidget<RoadmapWatchListData> {
  readonly key: WidgetKey = 'roadmap.watch-list';

  /** WO-2026-12 W-7: the roadmap's scenario is on — this widget shows its answer, under the banner (never in the builder's preview). */
  private readonly scenario = inject(RoadmapScenarioStore, { optional: true });
  readonly scenarioOn = computed(() => !!this.scenario?.active());
  readonly plural = plural;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  readonly horizon = computed(() => monthName(this.data()?.horizonTo));

  readonly rows = computed<Row[]>(() => {
    const d = this.data();
    if (!d || !isReady(d)) return [];
    return (d.findings ?? []).map(finding => ({
      finding,
      parts: findingParts(finding, d.officeTitle),
      text: findingText(finding, d.officeTitle),
    }));
  });

  readonly subtitle = computed(() => {
    const d = this.data();
    if (!d || !isReady(d)) return 'Fixed rules over the months ahead';
    return `${plural(d.rules.length, 'rule')} from today to ${monthName(d.horizonTo)}`;
  });

  ruleLabel(rule: string): string {
    return RULE_LABEL[rule] ?? rule;
  }

  isProject(p: FindingPart): p is { project: PortfolioProjectRef } {
    return 'project' in p;
  }

  isMilestones(p: FindingPart): p is { milestones: PortfolioMilestoneRef[]; label: string } {
    return 'milestones' in p;
  }

  textOf(p: FindingPart): string {
    return 'text' in p ? p.text : '';
  }

  /** The project target with the project, else the project page (F-8). */
  openProject(p: PortfolioProjectRef): void {
    this.open({ kind: 'dashboard', target: 'project', projectId: p.id, departmentId: p.departmentKey ?? undefined });
  }

  openMilestones(f: RoadmapFinding, milestones: PortfolioMilestoneRef[], label: string): void {
    this.open(portfolioMilestonesDrill(label.charAt(0).toUpperCase() + label.slice(1), this.ruleLabel(f.rule), milestones));
  }
}
