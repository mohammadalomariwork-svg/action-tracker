import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { Observable, catchError, firstValueFrom, map, of, startWith, switchMap } from 'rxjs';

import { PagedResult } from '../../../../core/models/api-response.model';
import { ActionItem, ActionItemFilter } from '../../../../core/models/action-item.model';
import { showErrorHere } from '../../../../core/http/server-reason';
import { DashboardContextValues, WidgetKey, WidgetRef } from '../../../../models/dashboard-widget.model';
import {
  OfficeActionsTrackerData, OfficeTrackerColumn, OfficeTrackerView,
} from '../../../../models/office-tracker-widget.model';
import { DashboardWidgetService } from '../../../../services/dashboard-widget.service';
import { PriorityBadgeComponent } from '../../../../shared/components/priority-badge/priority-badge.component';
import { StatusBadgeComponent } from '../../../../shared/components/status-badge/status-badge.component';
import { AllPages, MAX_PAGE_SIZE, loadAllPages, missingCount } from '../../../../shared/utils/load-all-pages.util';
import { DashboardNavigator } from '../../dashboard-view/dashboard-navigator';
import { NewActionButtonComponent } from '../../new-action/new-action-button.component';
import { DashPanelComponent } from '../../shared/dash-panel.component';
import { DashboardWidget } from '../dashboard-widget';
import { WidgetStatusComponent } from '../widget-status.component';
import { PortfolioMessageComponent, isReady, plural, readyNote } from '../portfolio/portfolio-parts';
import {
  ALL_CHOICES, ChoiceOption, NUMERIC_COLUMNS, OFFICE_CREATORS_NOTE, PRIORITY_OPTIONS, SOURCE_OPTIONS, STATUS_OPTIONS,
  TRACKER_HEADERS, TrackerChoice, anyChoice, boardColumns, factsById, factsOf, ownerGroups, ownerText, ownersFull,
  trackerFilter, trackerSheet,
} from './office-tracker-parts';

/** What one load of the list asks for. */
interface ListRequest {
  ref: WidgetRef;
  workspaceId?: string;
  context: DashboardContextValues;
  filter: Omit<ActionItemFilter, 'pageNumber' | 'pageSize' | 'sortBy' | 'sortDescending'>;
  /** Table: one page; Board / By owner: every page. */
  all: boolean;
  page: number;
  size: number;
}

/** The rows shown and how many the server counted; `missing` = counted but not loaded (a capped load). */
interface ListState {
  items: ActionItem[];
  total: number;
  missing: number;
  loading: boolean;
  /** Set when the load failed: the server's reason, or ours. */
  error: string | null;
}

const NO_LIST: ListState = { items: [], total: 0, missing: 0, loading: false, error: null };

const VIEWS: readonly { value: OfficeTrackerView; label: string; icon: string }[] = [
  { value: 'table', label: 'Table', icon: 'bi bi-table' },
  { value: 'board', label: 'Board', icon: 'bi bi-kanban' },
  { value: 'owner', label: 'By owner', icon: 'bi bi-person-lines-fill' },
];

const LOAD_FAILED = 'The office actions could not be loaded.';

/**
 * `office.actions-tracker` (WO-2026-12 W-4) — the office actions (AM-2, IOfficeScopeService) as a tracker: filters by
 * status, source, priority and owner; views Table (the `columns` chosen, `pageSize` rows a page), Board (by status,
 * read-only — a status changes on the action's own page, through the status workflow) and By owner. **Every row comes
 * from the widget's /items — the action-item list with `createdByOfficeOf` and the F-5 filters — never a second query
 * path**; the widget's data adds only what the list lacks (department, days overdue, last update, extension request).
 * "New action" is the dashboard's own New Action (`NewActionLauncher`); "Export to Excel" writes every row of the
 * filters chosen through the xlsx module loaded on the click.
 */
@Component({
  selector: 'app-office-actions-tracker-widget',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe, RouterLink, PriorityBadgeComponent, StatusBadgeComponent, NewActionButtonComponent, DashPanelComponent,
    WidgetStatusComponent, PortfolioMessageComponent,
  ],
  templateUrl: './office-actions-tracker-widget.component.html',
  styleUrls: ['../portfolio/portfolio-table.scss', '../department/department-view.scss', './office-tracker.scss'],
})
export class OfficeActionsTrackerWidgetComponent extends DashboardWidget<OfficeActionsTrackerData> {
  readonly key: WidgetKey = 'office.actions-tracker';
  private readonly navigator = inject(DashboardNavigator, { optional: true });
  private readonly widgets = inject(DashboardWidgetService);

  readonly headers = TRACKER_HEADERS;
  readonly views = VIEWS;
  readonly statusOptions = STATUS_OPTIONS;
  readonly sourceOptions = SOURCE_OPTIONS;
  readonly priorityOptions = PRIORITY_OPTIONS;
  readonly creators = OFFICE_CREATORS_NOTE;
  readonly plural = plural;
  readonly ownerText = ownerText;
  readonly ownersFull = ownersFull;
  readonly uid = Math.random().toString(36).slice(2, 8);

  readonly ready = computed(() => isReady(this.data()));
  readonly note  = computed(() => readyNote(this.data()));
  /** On a dashboard page (not the builder's preview, which lists nothing): the list loads. */
  readonly onPage = !!this.navigator;

  /** One element as the whole block each, so they are projected into the panel's header. */
  readonly showNew    = computed(() => this.ready() && this.onPage && !!this.data()?.showNewAction);
  readonly showExport = computed(() => this.ready() && this.onPage && !!this.data()?.showExport);

  readonly choice = signal<TrackerChoice>(ALL_CHOICES);
  readonly filtered = computed(() => anyChoice(this.choice()));
  /** The view shown: the `view` setting until the viewer picks another. */
  readonly view = linkedSignal<OfficeTrackerView>(() => this.data()?.defaultView ?? 'table');
  private readonly page = signal(0);
  private readonly reloads = signal(0);

  readonly ownerOptions = computed<ChoiceOption[]>(() => [
    { value: 'all', label: 'All owners' },
    ...(this.data()?.owners ?? []).map(o => ({ value: o.userId, label: o.open > 0 ? `${o.name} (${o.open} open)` : o.name })),
  ]);
  readonly columns = computed<readonly OfficeTrackerColumn[]>(() => this.data()?.columns ?? []);
  readonly size = computed(() => Math.max(1, this.data()?.pageSize || this.setting('pageSize')));
  private readonly facts = computed(() => factsById(this.data()));

  readonly subtitle = computed(() => {
    const d = this.data();
    if (!d || !isReady(d)) return 'Action items created by the office';
    return `${plural(d.total, 'office action')} · ${d.open} open · ${d.overdue} overdue`;
  });

  // ── The list ─────────────────────────────────────────────

  private readonly request = computed<ListRequest | null>(() => {
    const d = this.data();
    const ref = this.widgetRef();
    if (!this.navigator || !ref || !d || !isReady(d)) return null;
    const scope = this.navigator.listScope();
    const all = this.view() !== 'table';
    this.reloads();
    return {
      ref, workspaceId: scope.workspaceId, context: scope.context, filter: trackerFilter(d.officeWorkspaceId, this.choice()),
      all, page: all ? 0 : this.page(), size: this.size(),
    };
  });

  readonly list = signal<ListState>(NO_LIST);

  constructor() {
    super();
    // A new request keeps the rows shown until its answer comes (the pager keeps the focus); a failure says why.
    toObservable(this.request).pipe(
      switchMap(req => req
        ? this.load(req).pipe(
            map(r => ({ ...r, loading: false, error: null } as ListState)),
            startWith(null),
            catchError(err => of({ ...NO_LIST, error: showErrorHere(err) ?? LOAD_FAILED })))
        : of(NO_LIST)),
      takeUntilDestroyed(),
    ).subscribe(state => {
      if (state === null) this.list.update(l => ({ ...l, loading: true, error: null }));
      else this.list.set(state);
    });
  }

  private pageOf(req: ListRequest, pageNumber: number, pageSize: number): Observable<PagedResult<ActionItem>> {
    const filter: ActionItemFilter = {
      ...(req.workspaceId ? { workspaceId: req.workspaceId } : {}),
      ...req.filter,
      pageNumber, pageSize, sortBy: 'due', sortDescending: false,
    };
    return this.widgets.getItems(req.ref, filter, false, undefined, req.context).pipe(map(r => r.data));
  }

  private load(req: ListRequest): Observable<Omit<ListState, 'loading' | 'error'>> {
    if (!req.all) {
      return this.pageOf(req, req.page + 1, req.size).pipe(map(p => ({ items: p.items, total: p.totalCount, missing: 0 })));
    }
    return this.loadAll(req).pipe(map(all => ({ items: all.items, total: all.totalCount, missing: missingCount(all) })));
  }

  /** Every row of the filters (Board, By owner, the export), a page of 100 at a time in the list's order. */
  private loadAll(req: ListRequest): Observable<AllPages<ActionItem>> {
    return loadAllPages<ActionItem>(n => this.pageOf(req, n, MAX_PAGE_SIZE));
  }

  // ── Table ────────────────────────────────────────────────

  readonly pages = computed(() => Math.max(1, Math.ceil(this.list().total / this.size())));
  /** The page asked for, kept inside the pages the list has (fewer rows after a refresh or another filter). */
  readonly pageIndex = computed(() => Math.min(this.page(), this.pages() - 1));
  readonly from = computed(() => (this.list().total ? this.pageIndex() * this.size() + 1 : 0));
  readonly to   = computed(() => Math.min(this.list().total, this.pageIndex() * this.size() + this.list().items.length));

  go(step: number): void {
    if (this.list().loading) return;
    this.page.set(Math.min(Math.max(0, this.pageIndex() + step), this.pages() - 1));
  }

  numeric(c: OfficeTrackerColumn): boolean {
    return NUMERIC_COLUMNS.has(c);
  }

  daysOverdue(item: ActionItem): number {
    return factsOf(this.facts(), item)?.daysOverdue ?? 0;
  }
  department(item: ActionItem): string {
    return factsOf(this.facts(), item)?.departmentName ?? '—';
  }
  lastUpdate(item: ActionItem): string | null {
    return factsOf(this.facts(), item)?.lastUpdateAt ?? null;
  }
  extension(item: ActionItem): boolean {
    return !!factsOf(this.facts(), item)?.hasExtensionRequest;
  }

  // ── Board and By owner ───────────────────────────────────

  readonly board  = computed(() => boardColumns(this.list().items));
  readonly owners = computed(() => ownerGroups(this.list().items));

  // ── Filters and views ────────────────────────────────────

  set(name: keyof TrackerChoice, event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    this.choice.update(c => ({ ...c, [name]: value }));
    this.page.set(0);
  }

  clearFilters(): void {
    this.choice.set(ALL_CHOICES);
    this.page.set(0);
  }

  setView(view: OfficeTrackerView): void {
    this.view.set(view);
    this.page.set(0);
  }

  reload(): void {
    this.reloads.update(n => n + 1);
  }

  // ── Export ───────────────────────────────────────────────

  readonly exporting = signal(false);
  readonly exportError = signal<string | null>(null);

  /** Every row of the filters chosen (not only this page) with the columns shown; xlsx is loaded on the click. */
  async exportExcel(): Promise<void> {
    const d = this.data();
    const req = this.request();
    if (!d || !req || this.exporting()) return;
    this.exporting.set(true);
    this.exportError.set(null);
    try {
      const all = await firstValueFrom(this.loadAll(req));
      const sheet = trackerSheet(d, all.items);
      await this.writeFile(sheet.rows, sheet.fileName);
      const missing = missingCount(all);
      if (missing > 0) this.exportError.set(`${plural(missing, 'row')} of ${all.totalCount} could not be loaded; the file holds the rest.`);
    } catch (err) {
      this.exportError.set(showErrorHere(err) ?? 'The Excel file could not be made. Try again.');
    } finally {
      this.exporting.set(false);
    }
  }

  /** Writes the file through the xlsx module, loaded here — on the click, never with the dashboard. */
  protected async writeFile(rows: (string | number)[][], fileName: string): Promise<void> {
    const { writeOfficeTrackerXlsx } = await import('./office-tracker-export');
    writeOfficeTrackerXlsx(rows, fileName);
  }
}
