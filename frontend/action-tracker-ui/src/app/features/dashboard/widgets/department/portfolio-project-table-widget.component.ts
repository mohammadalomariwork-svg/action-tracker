import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { DatePipe } from '@angular/common';

import { WidgetKey } from '../../../../models/dashboard-widget.model';
import {
  ProjectTableData, ProjectTableRow, ProjectTableColumn, ProjectTableSort,
} from '../../../../models/department-view-widget.model';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { pct } from '../../shared/chart-theme';
import { RagBadgeComponent } from '../../shared/rag.component';
import { ActionDrill } from '../../shared/drilldown.model';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { doneVsPlanWords, varianceWords } from '../drill-rows';
import { PortfolioMessageComponent, isReady, plural, readyNote } from '../portfolio/portfolio-parts';
import { projectTableSheet, signedDays } from './department-view-parts';

/** The column headers (the catalogue's option labels). "Actions done / plan" is Actions done against the planned % (AM-11). */
export const PROJECT_TABLE_HEADERS: Readonly<Record<ProjectTableColumn, string>> = {
  department: 'Department',
  type: 'Type',
  status: 'Status',
  rag: 'RAG',
  pm: 'Project manager',
  doneVsPlan: 'Actions done / plan',
  completion: 'Completion',
  nextMilestone: 'Next milestone',
  due: 'Planned end',
  variance: 'Variance (WD)',
  openActions: 'Open actions',
  lastUpdate: 'Last update',
};

const NUMERIC: ReadonlySet<ProjectTableColumn> = new Set<ProjectTableColumn>(['doneVsPlan', 'completion', 'variance', 'openActions']);

const SORTED_BY: Readonly<Record<ProjectTableSort, string>> = {
  rag: 'RAG, worst first',
  variance: 'most behind baseline first',
  plannedEnd: 'planned end, soonest first',
  lastUpdate: 'longest without an update first',
  code: 'code',
  name: 'name',
};

/**
 * `portfolio.project-table` (WO-2026-12 W-2) — the office's projects (the department tab narrows them, F-8) in the server's
 * order (the `sortBy` setting), the `columns` chosen, `pageSize` rows a page. A project opens the project target, else its
 * page; its open and overdue actions list its items. "Export to Excel" writes every row, not only the page, with the
 * columns shown. Completion is a column of its own, beside — never against — Actions done / plan (AM-11).
 */
@Component({
  selector: 'app-portfolio-project-table-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DashPanelComponent, RagBadgeComponent, WidgetStatusComponent, PortfolioMessageComponent],
  template: `
    <app-dash-panel title="Projects" [subtitle]="subtitle()" icon="bi bi-table">
      @if (canExport()) {
        <button panelActions type="button" class="btn btn-sm btn-outline-primary" [disabled]="exporting()" (click)="exportExcel()">
          <i class="bi bi-file-earmark-spreadsheet" aria-hidden="true"></i> Export to Excel
        </button>
      }
      @if (loading() || failed()) {
        <app-widget-status [loading]="loading()" [failed]="failed()" failedText="Projects could not be loaded."
                           (retry)="retry.emit()" />
      } @else if (data(); as d) {
        @if (!ready()) {
          <app-portfolio-message [text]="d.message ?? 'There is nothing to show here.'" />
        } @else if (d.rows.length === 0) {
          <p class="panel-empty">{{ d.includeNotStarted ? 'No project is under way or waiting to start.' : 'No project is under way.' }}</p>
        } @else {
          <div class="dash-table-wrap">
            <table class="dash-table">
              <caption class="visually-hidden">Projects, sorted by {{ sortedBy() }}; rows {{ from() }} to {{ to() }} of {{ d.total }}</caption>
              <thead>
                <tr>
                  <th scope="col">Project</th>
                  @for (c of d.columns; track c) {
                    <th scope="col" [class.num]="numeric(c)">{{ headers[c] }}</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (r of d.rows; track r.project.id; let i = $index) {
                  <tr [class.off-page]="!onPage(i)" (click)="openProject(r)">
                    <th scope="row">
                      <div class="cell-title">
                        <button type="button" class="row-btn" (click)="openProject(r); $event.stopPropagation()">{{ r.project.name }}</button>
                        <small>{{ r.project.code }}</small>
                      </div>
                    </th>
                    @for (c of d.columns; track c) {
                      @switch (c) {
                        @case ('department') { <td>{{ r.project.departmentName ?? '—' }}</td> }
                        @case ('type') { <td>{{ r.project.typeLabel }}</td> }
                        @case ('status') { <td>{{ r.project.statusLabel }}</td> }
                        @case ('rag') {
                          <td>@if (r.project.rag) { <app-rag-badge [rag]="r.project.rag" /> } @else { <span class="quiet">Not started</span> }</td>
                        }
                        @case ('pm') { <td>{{ r.projectManagerName || '—' }}</td> }
                        @case ('doneVsPlan') {
                          <td class="num text-nowrap">
                            <span aria-hidden="true">{{ pct(r.project.actionsDone) }} / {{ r.project.plannedPercent == null ? '—' : pct(r.project.plannedPercent) }}</span>
                            <span class="visually-hidden">{{ doneVsPlanWords(r.project.actionsDone, r.project.plannedPercent) }}</span>
                          </td>
                        }
                        @case ('completion') {
                          <td class="num"><span class="visually-hidden">Completion </span>{{ pct(r.timeCompletion) }}</td>
                        }
                        @case ('nextMilestone') {
                          <td class="cell-text">
                            @if (r.nextMilestone; as m) {
                              @if (m.isGate) { <span class="ms-mark"><i class="bi bi-diamond-fill" aria-hidden="true"></i>Gate</span> }
                              @if (m.isKeyMilestone) { <span class="ms-mark"><i class="bi bi-star-fill" aria-hidden="true"></i>Key</span> }
                              {{ m.name }}
                              <small>{{ m.plannedDueDate | date:'MMM d, y':'UTC' }}@if (m.forecastLabel) { · {{ m.forecastLabel }} }</small>
                            } @else { — }
                          </td>
                        }
                        @case ('due') { <td class="text-nowrap">{{ r.project.plannedEndDate | date:'MMM d, y':'UTC' }}</td> }
                        @case ('variance') {
                          <td class="num" [class.bad]="r.project.isBehindSchedule">
                            <span aria-hidden="true">{{ signedDays(r.project.varianceWorkingDays) }}</span>
                            <span class="visually-hidden">{{ varianceWords(r.project.varianceWorkingDays) ?? 'No baseline' }}</span>
                          </td>
                        }
                        @case ('openActions') {
                          <td class="num text-nowrap">
                            <button type="button" class="fig" [class.fig--zero]="r.actionsOpen === 0"
                                    [attr.aria-label]="plural(r.actionsOpen, 'open action') + ' of ' + r.project.name"
                                    (click)="openActions(r, false); $event.stopPropagation()">{{ r.actionsOpen }}</button>
                            @if (r.actionsOverdue > 0) {
                              <span class="sep" aria-hidden="true">·</span>
                              <button type="button" class="fig fig--bad"
                                      [attr.aria-label]="r.actionsOverdue + ' overdue of ' + r.project.name"
                                      (click)="openActions(r, true); $event.stopPropagation()">{{ r.actionsOverdue }} overdue</button>
                            }
                          </td>
                        }
                        @case ('lastUpdate') {
                          <td>
                            <span class="text-nowrap">@if (r.lastStatusUpdateAt) { {{ r.lastStatusUpdateAt | date:'MMM d, y':'UTC' }} } @else { Never }</span>
                            <!-- The chip may drop under the date where the column is narrow (the printed page). -->
                            @if (r.isStale) { <span class="chip chip--warn">Stale</span> }
                          </td>
                        }
                      }
                    }
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (pages() > 1) {
            <nav class="pager" aria-label="Pages of projects">
              <!-- aria-disabled, not disabled: the button keeps the focus when the last (first) page is reached. -->
              <button type="button" class="btn btn-sm btn-outline-secondary" [class.disabled]="pageIndex() === 0"
                      [attr.aria-disabled]="pageIndex() === 0" (click)="go(-1)">
                <i class="bi bi-chevron-left" aria-hidden="true"></i> Previous
              </button>
              <span class="pager__where" aria-live="polite">Rows {{ from() }}–{{ to() }} of {{ d.total }}</span>
              <button type="button" class="btn btn-sm btn-outline-secondary" [class.disabled]="pageIndex() >= pages() - 1"
                      [attr.aria-disabled]="pageIndex() >= pages() - 1" (click)="go(1)">
                Next <i class="bi bi-chevron-right" aria-hidden="true"></i>
              </button>
            </nav>
          }
          @if (exportError(); as e) { <p class="export-error" role="alert">{{ e }}</p> }
          @if (note(); as n) { <app-portfolio-message class="d-block mt-2" [text]="n" [note]="true" /> }
        }
      }
    </app-dash-panel>
  `,
  styleUrls: ['../portfolio/portfolio-table.scss', './department-view.scss'],
})
export class PortfolioProjectTableWidgetComponent extends DashboardWidget<ProjectTableData> {
  readonly key: WidgetKey = 'portfolio.project-table';
  readonly headers = PROJECT_TABLE_HEADERS;
  readonly pct = pct;
  readonly plural = plural;
  readonly signedDays = signedDays;
  readonly varianceWords = varianceWords;
  readonly doneVsPlanWords = doneVsPlanWords;

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  /** One element as the whole block, so it is projected into the panel's header (a nested block would land in the body). */
  readonly canExport = computed(() => this.ready() && (this.data()?.rows.length ?? 0) > 0);

  private readonly page = signal(0);
  readonly exporting = signal(false);
  readonly exportError = signal<string | null>(null);

  readonly size = computed(() => Math.max(1, this.data()?.pageSize || this.setting('pageSize')));
  readonly pages = computed(() => Math.ceil((this.data()?.rows.length ?? 0) / this.size()));
  /** The page asked for, kept inside the pages the data has (fewer rows after a refresh or another department). */
  readonly pageIndex = computed(() => Math.min(this.page(), Math.max(0, this.pages() - 1)));
  readonly shown = computed(() => {
    const start = this.pageIndex() * this.size();
    return (this.data()?.rows ?? []).slice(start, start + this.size());
  });
  readonly from = computed(() => (this.data()?.rows.length ? this.pageIndex() * this.size() + 1 : 0));
  readonly to   = computed(() => this.pageIndex() * this.size() + this.shown().length);

  readonly sortedBy = computed(() => SORTED_BY[this.data()?.sortBy ?? 'rag'] ?? SORTED_BY.rag);
  readonly subtitle = computed(() => {
    const d = this.data();
    if (!d || !isReady(d)) return 'The office\'s projects';
    return `${plural(d.total, 'project')} · sorted by ${this.sortedBy()}`;
  });

  /** Every row is in the table; the other pages' rows are hidden on screen and printed on paper (with no pager). */
  onPage(i: number): boolean {
    const start = this.pageIndex() * this.size();
    return i >= start && i < start + this.size();
  }

  numeric(c: ProjectTableColumn): boolean {
    return NUMERIC.has(c);
  }

  go(step: number): void {
    this.page.set(Math.min(Math.max(0, this.pageIndex() + step), Math.max(0, this.pages() - 1)));
  }

  /** The project target with the project, else the project page (F-8). */
  openProject(r: ProjectTableRow): void {
    this.open({ kind: 'dashboard', target: 'project', projectId: r.project.id, departmentId: r.project.departmentKey ?? undefined });
  }

  /** The project's items (every item, not only office actions): open, or open and overdue. */
  openActions(r: ProjectTableRow, overdue: boolean): void {
    const drill: ActionDrill = {
      kind: 'actions', scope: 'all', groupByStatus: true,
      title: `${r.project.code} ${r.project.name} — ${overdue ? 'overdue' : 'open'} actions`,
      subtitle: overdue ? 'The project\'s items, open and overdue' : 'The project\'s items, open',
      filter: { projectId: r.project.id, ...(overdue ? { overdueOnly: true } : { openOnly: true }) },
    };
    this.open(drill);
  }

  /** Every row (not only this page) with the columns shown; the writer (and xlsx) is loaded on the click, not with the dashboard. */
  async exportExcel(): Promise<void> {
    const d = this.data();
    if (!d || this.exporting()) return;
    this.exporting.set(true);
    this.exportError.set(null);
    try {
      const { writeProjectTableXlsx } = await import('./project-table-export');
      const sheet = projectTableSheet(d);
      writeProjectTableXlsx(sheet.rows, sheet.fileName);
    } catch {
      this.exportError.set('The Excel file could not be made. Try again.');
    } finally {
      this.exporting.set(false);
    }
  }
}
