import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import { ProjectLatestStatusData } from '../../../../models/project-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { PortfolioMessageComponent } from '../portfolio/portfolio-parts';
import { projectSentence, projectShown, projectSubtitle } from './project-parts';

/** About how many characters a line of the third-width panel holds — to decide whether "Show more" has anything to add. */
const CHARS_PER_LINE = 60;

/** The lines a text takes: each of its own lines, wrapped at about {@link CHARS_PER_LINE} characters. */
export function textLines(text: string | null | undefined): number {
  if (!text) return 0;
  return text.split('\n').reduce((n, line) => n + Math.max(1, Math.ceil(line.length / CHARS_PER_LINE)), 0);
}

/**
 * `project.latest-status` (WO-2026-12 W-3) — Done, Next and Blockers of the project's last submitted status update (F-2;
 * a draft never shows), its headline and ask, the stale notice and the last "Request status update". Every text is
 * shown as text, never as markup; each is cut after the `lines` setting with "Show more". Opens the project's Status
 * updates view.
 */
@Component({
  selector: 'app-project-latest-status-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, DashPanelComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Latest status update" [subtitle]="subtitle()" icon="bi bi-megaphone">
      @if (shown()) {
        <a panelActions class="btn btn-sm btn-outline-primary" [routerLink]="['/projects', data()!.project!.id]"
           [queryParams]="{ view: 'updates' }">Status updates</a>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="The status update could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!shown()) {
          <app-portfolio-message [text]="sentence()" />
        } @else {
          @if (d.isStale) {
            <p class="ls__stale" role="note">
              <i class="bi bi-hourglass-bottom" aria-hidden="true"></i>
              Stale: {{ d.staleDays }} days without a status update.
            </p>
          }
          @if (d.updateId) {
            <p class="pw-meta ls__by">
              Report of {{ d.reportDate | date:'MMM d, y':'UTC' }}@if (d.authorName) { by {{ d.authorName }}},
              submitted {{ d.submittedAt | date:'MMM d, y':'UTC' }}
            </p>
            @if (d.headlineIssue) { <p class="ls__headline"><span class="pw-label">Headline</span> {{ d.headlineIssue }}</p> }
            <div class="ls__texts" [id]="textsId">
              @for (t of texts(); track t.label) {
                <div class="ls__part">
                  <h3 class="pw-label">{{ t.label }}</h3>
                  <p class="pw-text ls__text" [class.ls__text--cut]="!expanded()" [style.--ls-lines]="d.lines">{{ t.text }}</p>
                </div>
              }
            </div>
            @if (longer()) {
              <button type="button" class="btn btn-sm btn-link p-0" [attr.aria-expanded]="expanded()" [attr.aria-controls]="textsId"
                      (click)="expanded.set(!expanded())">{{ expanded() ? 'Show less' : 'Show more' }}</button>
            }
            @if (d.askOfSponsor) { <p class="pw-text"><span class="pw-label">Ask of the sponsor</span> {{ d.askOfSponsor }}</p> }
          } @else {
            <p class="panel-empty">{{ d.isWatched ? 'No status update has been submitted yet.' : 'This project has no submitted status update.' }}</p>
          }
          <p class="ls__request">
            @if (d.lastRequestAt) {
              Last requested {{ d.lastRequestAt | date:'MMM d, y':'UTC' }}@if (d.lastRequestedByName) { by {{ d.lastRequestedByName }}}.
            } @else {
              No update requested yet.
            }
          </p>
        }
      }
    </app-dash-panel>
  `,
  styleUrl: './project-widget.scss',
  styles: [`
    .ls__stale {
      display: flex; align-items: center; gap: 6px; margin: 0 0 10px; padding: 0.45rem 0.7rem;
      border-radius: var(--r-md); background: rgba(var(--warnr), 0.14); color: var(--warn); font-size: 12.5px; font-weight: 600;
    }
    .ls__by { margin: 0 0 6px; }
    .ls__headline { margin: 0 0 8px; font-size: 13px; font-weight: 600; color: var(--t1); overflow-wrap: anywhere; }
    .ls__texts { display: flex; flex-direction: column; gap: 8px; }
    .ls__part h3 { margin: 0; }
    .ls__text--cut { display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: var(--ls-lines, 4); line-clamp: var(--ls-lines, 4); overflow: hidden; }
    .ls__request { margin: 10px 0 0; font-size: 12px; color: var(--t2); }
    @media print { .ls__text--cut { display: block; -webkit-line-clamp: unset; line-clamp: unset; overflow: visible; } }
  `],
})
export class ProjectLatestStatusWidgetComponent extends DashboardWidget<ProjectLatestStatusData> {
  readonly key: WidgetKey = 'project.latest-status';
  private static next = 0;
  readonly textsId = `ls-texts-${++ProjectLatestStatusWidgetComponent.next}`;

  readonly shown    = computed(() => projectShown(this.data()));
  readonly sentence = computed(() => projectSentence(this.data()));
  readonly subtitle = computed(() => projectSubtitle(this.data()));
  readonly expanded = signal(false);

  /** Done, Next, Blockers — the ones written. */
  readonly texts = computed(() => {
    const d = this.data();
    return ([['Done', d?.done], ['Next', d?.next], ['Blockers', d?.blockers]] as const)
      .filter(([, text]) => !!text)
      .map(([label, text]) => ({ label, text: text as string }));
  });

  /** Some text takes more lines than the setting shows: "Show more" has something to add. */
  readonly longer = computed(() => {
    const lines = this.data()?.lines ?? this.setting('lines');
    return this.texts().some(t => textLines(t.text) > lines);
  });
}
