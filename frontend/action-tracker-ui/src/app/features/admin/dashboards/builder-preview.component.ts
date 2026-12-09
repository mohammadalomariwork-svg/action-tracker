import {
  AfterViewInit, ChangeDetectionStrategy, Component, DestroyRef, ElementRef, computed, inject, input, signal, viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { catchError, debounceTime, distinctUntilChanged, map, of, switchMap, tap } from 'rxjs';

import { showErrorHere } from '../../../core/http/server-reason';
import { AuthService } from '../../../core/services/auth.service';
import { DashboardPreview, DashboardTargetInput } from '../../../models/dashboard-admin.model';
import { DashboardViewWidget, WidgetKey, WidgetState } from '../../../models/dashboard-widget.model';
import { PersonOption } from '../../../models/project-people.model';
import { DashboardAdminService } from '../../../services/dashboard-admin.service';
import { PersonPickerComponent } from '../../../shared/components/person-picker/person-picker.component';
import { DashboardBodyComponent } from '../../dashboard/dashboard-view/dashboard-body.component';
import { BuilderLookups, LOOKUP_NOTES } from './builder-lookups';
import { DashboardDraft, HIDDEN_REASON_LABEL, previewBody } from './dashboard-draft';

/** A key no widget is registered for: the host draws a titled panel with the note instead (figures the caller may not see). */
const NO_FIGURES = 'preview.no-figures' as WidgetKey;

type Mode = 'all' | 'role' | 'user';

/**
 * The builder's Preview (WO-2026-11 D-4): the draft — saved or not — drawn by the dashboards' own renderer
 * (`DashboardBodyComponent`) with the **administrator's own figures** from `POST /api/admin/dashboards/preview`.
 * "Preview as" a role or a user (decision 3 b: Roles.View / UserManagement.View) shows their tabs and the widgets
 * they would get, and why the others are missing; the figures stay the administrator's — the server computes
 * nothing for the person previewed and the page says so. Look only (decision 5): a click on a figure is caught
 * before it reaches the widget and a note says lists open on the dashboard itself.
 */
@Component({
  selector: 'app-builder-preview',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, PersonPickerComponent, DashboardBodyComponent],
  templateUrl: './builder-preview.component.html',
  styleUrl: './builder-preview.component.scss',
})
export class BuilderPreviewComponent implements AfterViewInit {
  private readonly api = inject(DashboardAdminService);
  private readonly destroyRef = inject(DestroyRef);
  readonly lookups = inject(BuilderLookups);

  readonly draft       = input.required<DashboardDraft>();
  readonly dashboardId = input.required<string>();

  private readonly body = viewChild<ElementRef<HTMLElement>>('body');

  private readonly user = toSignal(inject(AuthService).currentUser$, { initialValue: null });
  readonly me = computed(() => this.user()?.displayName || 'you');

  readonly mode     = signal<Mode>('all');
  readonly roleId   = signal('');
  readonly person   = signal<PersonOption[]>([]);
  private readonly thisYear = new Date().getFullYear();
  readonly years    = [this.thisYear - 2, this.thisYear - 1, this.thisYear, this.thisYear + 1];
  readonly year     = signal(this.thisYear);
  readonly workspaceId = signal('');

  readonly result   = signal<DashboardPreview | null>(null);
  readonly loading  = signal(false);
  readonly error    = signal<string | null>(null);
  readonly lookOnly = signal(false);

  readonly rolesNote = computed(() => this.lookups.roles() === null
    ? (this.lookups.canListRoles ? 'The roles could not be loaded.' : LOOKUP_NOTES.roles) : null);
  readonly usersNote = LOOKUP_NOTES.users;
  readonly reasonLabel = HIDDEN_REASON_LABEL;

  /** Who the layout is for; null = everyone who sees every widget, or nobody chosen yet. */
  readonly as = computed<DashboardTargetInput | null>(() => {
    if (this.mode() === 'role' && this.roleId()) return { targetType: 'role', targetId: this.roleId() };
    if (this.mode() === 'user' && this.person().length) return { targetType: 'user', targetId: this.person()[0].userId };
    return null;
  });
  readonly waitingForWho = computed(() => this.mode() !== 'all' && !this.as());

  /** Bumped by Try again: the same request runs once more. */
  private readonly attempt = signal(0);

  private readonly request = computed(() => this.waitingForWho() ? null : {
    body: previewBody(this.draft(), this.dashboardId(), this.as() ?? undefined),
    year: this.year(),
    workspaceId: this.workspaceId() || undefined,
    attempt: this.attempt(),
  });

  /** The widgets drawn, as the renderer takes them. */
  readonly widgets = computed<DashboardViewWidget[]>(() => {
    const result = this.result();
    if (!result) return [];
    const uids = this.draft().widgets.map(w => w.uid);
    return result.widgets.filter(w => w.shown).map(w => ({
      id: uids[w.index] ?? `w${w.index}`,
      widgetKey: (w.dataShown ? w.widgetKey : NO_FIGURES) as WidgetKey,
      title: w.title, customTitle: w.customTitle ?? null, takesYear: w.takesYear, colSpan: w.colSpan, sortOrder: w.index,
      settings: w.settings ?? {}, workspaceFilter: w.workspaceFilter ?? 'follows',
    }));
  });

  /** WO-2026-15 DB-1: the preview offers a workspace, so a widget that does not follow it says so (as on the dashboard). */
  readonly workspaceFilterShown = computed(() => (this.result()?.workspaces?.length ?? 0) > 0);

  readonly states = computed<ReadonlyMap<string, WidgetState<unknown>>>(() => {
    const result = this.result();
    const uids = this.draft().widgets.map(w => w.uid);
    return new Map((result?.widgets ?? []).filter(w => w.shown).map(w => [
      uids[w.index] ?? `w${w.index}`, { data: w.data ?? null, loading: false, failed: w.failed },
    ]));
  });

  readonly notes = computed<ReadonlyMap<string, string | null | undefined>>(() => {
    const uids = this.draft().widgets.map(w => w.uid);
    return new Map((this.result()?.widgets ?? []).map(w => [uids[w.index] ?? `w${w.index}`, w.note]));
  });

  readonly hidden = computed(() => (this.result()?.widgets ?? []).filter(w => !w.shown));

  /**
   * WO-2026-12 F-8: the draft's filter bar, drawn as it opens ("All") — the preview shows every department and project
   * the administrator sees; viewers narrow it on the dashboard itself. Null = no control switched on.
   */
  readonly filterBar = computed(() => {
    const context = this.draft().context;
    const bar = context.filterBar;
    const controls = [
      bar.departments ? (context.requires === 'department' ? 'Department: chosen by the viewer' : 'Department: All departments') : null,
      bar.projectType ? 'Type: All types' : null,
      bar.rag ? 'RAG: All' : null,
      bar.period ? 'Period: This quarter' : null,
    ].filter((c): c is string => c !== null);
    return controls.length ? controls : null;
  });

  /** What a viewer opens the dashboard with, when it requires something. */
  readonly requiresNote = computed(() => {
    const requires = this.draft().context.requires;
    return requires === 'department'
      ? 'Viewers open this dashboard for one department: without one they get a list of departments to choose from. The preview counts every department you see.'
      : requires === 'project'
        ? 'Viewers open this dashboard for one project: without one they get a list of projects to choose from. The preview counts every project you see.'
        : null;
  });
  readonly takesYear = computed(() => this.widgets().some(w => w.takesYear));

  constructor() {
    toObservable(this.request).pipe(
      map(r => r && { ...r, key: JSON.stringify(r) }),
      distinctUntilChanged((a, b) => a?.key === b?.key),
      debounceTime(300),
      tap(r => { this.loading.set(!!r); this.error.set(null); if (!r) this.result.set(null); }),
      switchMap(r => !r ? of(null) : this.api.preview(r.body, { year: r.year, workspaceId: r.workspaceId }).pipe(
        catchError((err: HttpErrorResponse) => {
          this.error.set(showErrorHere(err) ?? 'The preview could not be loaded.');
          return of(null);
        }))),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe(result => {
      this.loading.set(false);
      if (result) {
        this.result.set(result);
        if (this.workspaceId() && !result.workspaces.some(w => w.id === this.workspaceId())) this.workspaceId.set('');
      }
    });
  }

  ngAfterViewInit(): void {
    // Look only: a click (or Enter / Space on a button or link) inside the drawn dashboard never reaches a widget.
    this.body()?.nativeElement.addEventListener('click', event => {
      if (!(event.target as HTMLElement).closest('button, a, canvas, [role="button"], [tabindex]')) return;
      event.preventDefault();
      event.stopPropagation();
      this.lookOnly.set(true);
    }, true);
  }

  setMode(mode: Mode): void {
    this.mode.set(mode);
  }

  retry(): void {
    this.attempt.update(n => n + 1);
  }
}
