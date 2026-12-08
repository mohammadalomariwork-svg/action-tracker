import {
  ChangeDetectionStrategy, Component, DestroyRef, Injector,
  afterNextRender, computed, effect, inject, input, signal, untracked, viewChild,
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

import { ToastService } from '../../../../core/services/toast.service';
import { PlanningPeriodService } from '../../../../services/planning-period.service';
import {
  PLANNING_PERIOD_KINDS, PLANNING_PERIOD_KIND_LABELS, PlanningPeriod, PlanningPeriodKind,
} from '../../../../models/planning-period.model';
import { WorkCalendar } from '../../../../models/work-calendar.model';
import { HasPermissionDirective } from '../../../../shared';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { showErrorHere } from '../../../../core/http/server-reason';
import {
  EMPTY_PLANNING_PERIOD_FORM, PLANNING_PERIOD_NAME_MAX, PlanningPeriodFormValues,
  planningPeriodForm, planningPeriodProblems, toPlanningPeriodInput,
} from '../../../../shared/utils/planning-period-rules.util';
import { formatDateRange, rangeLength } from '../calendar-ui';

/** A calendar the form can name; `note` marks one that cannot be chosen anew. */
interface CalendarChoice { id: string; name: string; note?: string }

/**
 * Admin Panel → Calendars → **Planning periods** (`/admin/calendars?tab=periods`, WO-2026-12 F-4).
 *
 * Named, inclusive ranges of days on one calendar or on every calendar. A **Freeze** period is
 * shaded on the project Gantt of every project whose workspace uses that calendar; an
 * **Information** period is kept for the roadmap. Periods do not change working-day maths, and
 * their own dates need not be working days.
 *
 * List (with "Show deleted"), a drawer to add and edit, delete (asks first) and restore. Controls
 * follow the routes' policies: New `Calendars.Create`, Edit and Restore `Calendars.Edit`, Delete
 * `Calendars.Delete`. The calendar list comes from the page (`calendars`: the live calendars); an
 * edit keeps a period's current calendar even when it is inactive or deleted (the server accepts
 * an unchanged one). Names are shown as text only.
 */
@Component({
  selector: 'app-planning-periods',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [HasPermissionDirective, ConfirmDialogComponent],
  templateUrl: './planning-periods.component.html',
  styleUrl: './planning-periods.component.scss',
  host: { '(document:keydown.escape)': 'onEscape($event)' },
})
export class PlanningPeriodsComponent {
  /** The live calendars (the page's list). */
  readonly calendars = input<WorkCalendar[]>([]);

  private readonly service    = inject(PlanningPeriodService);
  private readonly toast      = inject(ToastService);
  private readonly injector   = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);

  private readonly deleteDialog = viewChild<ConfirmDialogComponent>('deleteDialog');

  readonly kinds = PLANNING_PERIOD_KINDS;
  readonly kindLabels = PLANNING_PERIOD_KIND_LABELS;
  readonly nameMax = PLANNING_PERIOD_NAME_MAX;

  readonly periods     = signal<PlanningPeriod[]>([]);
  readonly loading     = signal(true);
  readonly loadFailed  = signal(false);
  readonly showDeleted = signal(false);
  readonly busyId      = signal<string | null>(null);

  /** The drawer: null = closed, 'new' = add, else the period being edited. */
  readonly drawer    = signal<'new' | PlanningPeriod | null>(null);
  readonly form      = signal<PlanningPeriodFormValues>({ ...EMPTY_PLANNING_PERIOD_FORM });
  readonly tried     = signal(false);
  readonly saving    = signal(false);
  readonly formError = signal<string | null>(null);

  readonly pendingDelete = signal<PlanningPeriod | null>(null);
  private  returnFocusTo: HTMLElement | null = null;

  readonly live    = computed(() => this.periods().filter(p => !p.isDeleted));
  readonly deleted = computed(() => this.periods().filter(p => p.isDeleted));
  readonly editing = computed(() => { const d = this.drawer(); return d && d !== 'new' ? d : null; });

  /** Active calendars, plus the edited period's own calendar when it is not one of them. */
  readonly calendarChoices = computed<CalendarChoice[]>(() => {
    const list: CalendarChoice[] = this.calendars()
      .filter(c => !c.isDeleted && c.isActive)
      .map(c => ({ id: c.id, name: c.name }));
    const e = this.editing();
    if (e?.workCalendarId && !list.some(c => c.id === e.workCalendarId)) {
      const known = this.calendars().find(c => c.id === e.workCalendarId);
      list.push({
        id: e.workCalendarId,
        name: e.workCalendarName ?? known?.name ?? 'Calendar',
        note: e.workCalendarDeleted ? 'deleted — applies to nothing' : 'inactive — kept until changed',
      });
    }
    return list;
  });

  readonly problems = computed(() => planningPeriodProblems(this.form()));
  readonly shownProblems = computed(() => this.tried() ? this.problems() : []);

  constructor() {
    effect(() => {
      this.showDeleted();
      untracked(() => this.load());
    });
  }

  // ── Loading ─────────────────────────────────────────────────────────────
  load(): void {
    this.loading.set(true);
    this.loadFailed.set(false);
    this.service.getAll({ includeDeleted: this.showDeleted() })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: r => { this.periods.set(r.data ?? []); this.loading.set(false); },
        error: () => { this.loading.set(false); this.loadFailed.set(true); },
      });
  }

  toggleDeleted(event: Event): void {
    this.showDeleted.set((event.target as HTMLInputElement).checked);
  }

  // ── Drawer ──────────────────────────────────────────────────────────────
  openNew(trigger: HTMLElement): void {
    this.openDrawer('new', { ...EMPTY_PLANNING_PERIOD_FORM }, trigger);
  }

  openEdit(p: PlanningPeriod, trigger: HTMLElement): void {
    this.openDrawer(p, planningPeriodForm(p), trigger);
  }

  private openDrawer(mode: 'new' | PlanningPeriod, values: PlanningPeriodFormValues, trigger: HTMLElement): void {
    this.returnFocusTo = trigger;
    this.form.set(values);
    this.tried.set(false);
    this.formError.set(null);
    this.saving.set(false);
    this.drawer.set(mode);
    afterNextRender(() => this.focus('pp-f-name'), { injector: this.injector });
  }

  closeDrawer(): void {
    if (this.saving()) return;
    this.drawer.set(null);
    this.restoreFocus();
  }

  setText(key: 'name' | 'startDate' | 'endDate' | 'workCalendarId', event: Event): void {
    this.patch({ [key]: (event.target as HTMLInputElement | HTMLSelectElement).value });
  }

  setKind(kind: PlanningPeriodKind): void {
    this.patch({ kind });
  }

  setActive(event: Event): void {
    this.patch({ isActive: (event.target as HTMLInputElement).checked });
  }

  private patch(values: Partial<PlanningPeriodFormValues>): void {
    this.form.set({ ...this.form(), ...values });
    this.formError.set(null);
  }

  nameLength(): number {
    return this.form().name.trim().length;
  }

  save(): void {
    const mode = this.drawer();
    if (!mode || this.saving()) return;
    this.tried.set(true);
    if (this.problems().length > 0) {
      afterNextRender(() => this.focus('pp-problems'), { injector: this.injector });
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    const body = toPlanningPeriodInput(this.form());
    const request = mode === 'new' ? this.service.create(body) : this.service.update(mode.id, body);
    request.subscribe({
      next: r => {
        this.saving.set(false);
        this.drawer.set(null);
        this.returnFocusTo = null;
        this.toast.success(`"${r?.data?.name ?? body.name}" ${mode === 'new' ? 'added' : 'saved'}.`);
        this.load();
        this.focusAfterLoad(`pp-${r?.data?.id ?? (mode === 'new' ? '' : mode.id)}`, 'pp-heading');
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        this.formError.set(showErrorHere(err) ?? 'The planning period could not be saved.');
        if (err.status === 404) this.load();
        afterNextRender(() => this.focus('pp-form-error'), { injector: this.injector });
      },
    });
  }

  onEscape(event: Event): void {
    if (!this.drawer() || this.saving() || document.querySelector('.modal.show')) return;
    event.preventDefault();
    this.closeDrawer();
  }

  /** Keeps Tab inside the open drawer. */
  trapTab(event: KeyboardEvent, panel: HTMLElement): void {
    if (event.key !== 'Tab') return;
    const focusable = Array.from(panel.querySelectorAll<HTMLElement>(
      'button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'));
    if (focusable.length === 0) return;
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
    else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
  }

  // ── Delete / restore ────────────────────────────────────────────────────
  askDelete(p: PlanningPeriod, trigger: HTMLElement): void {
    this.pendingDelete.set(p);
    this.returnFocusTo = trigger;
    this.deleteDialog()?.open();
  }

  readonly deleteMessage = computed(() => {
    const p = this.pendingDelete();
    return p ? `Delete "${p.name}"? It is no longer shown on any Gantt; it can be restored with "Show deleted".` : '';
  });

  onDeleteConfirmed(confirmed: boolean): void {
    const p = this.pendingDelete();
    this.pendingDelete.set(null);
    if (!confirmed || !p) { this.restoreFocus(); return; }
    this.busyId.set(p.id);
    this.service.delete(p.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.returnFocusTo = null;
        this.toast.success(`"${p.name}" deleted.`);
        this.load();
        this.focusAfterLoad('pp-new', 'pp-heading');
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        this.actionFailed(err, 'The planning period could not be deleted.');
        this.restoreFocus();
      },
    });
  }

  restore(p: PlanningPeriod): void {
    if (this.busyId()) return;
    this.busyId.set(p.id);
    this.service.restore(p.id).subscribe({
      next: () => {
        this.busyId.set(null);
        this.toast.success(`"${p.name}" restored.`);
        this.load();
        this.focusAfterLoad(`pp-${p.id}`, 'pp-heading');
      },
      error: (err: HttpErrorResponse) => {
        this.busyId.set(null);
        this.actionFailed(err, 'The planning period could not be restored.');
      },
    });
  }

  /** 403 / 409: the interceptor toasts the server's reason; a 404 (gone) is said here. */
  private actionFailed(err: HttpErrorResponse, fallback: string): void {
    if (err.status === 404) this.toast.error(showErrorHere(err) ?? 'The planning period is no longer there.');
    else if (err.status !== 400 && err.status !== 403 && err.status !== 409) this.toast.error(fallback);
    if (err.status === 404) this.load();
  }

  // ── Helpers ─────────────────────────────────────────────────────────────
  range(p: PlanningPeriod): string {
    return formatDateRange(p.startDate, p.endDate);
  }

  /** Calendar days, both ends counted. */
  days(p: PlanningPeriod): number {
    return rangeLength(p.startDate, p.endDate);
  }

  private focusAfterLoad(id: string, fallback?: string): void {
    const ref = effect(() => {
      if (this.loading()) return;
      untracked(() => afterNextRender(() => { if (!this.focus(id) && fallback) this.focus(fallback); },
        { injector: this.injector }));
      ref.destroy();
    }, { injector: this.injector, manualCleanup: true });
  }

  private focus(id: string): boolean {
    const el = document.getElementById(id) as HTMLElement | null;
    if (!el || (el as HTMLButtonElement).disabled) return false;
    el.focus();
    return true;
  }

  private restoreFocus(): void {
    const target = this.returnFocusTo;
    this.returnFocusTo = null;
    if (target) afterNextRender(() => {
      if (document.contains(target) && !(target as HTMLButtonElement).disabled) target.focus();
      else this.focus('pp-heading');
    }, { injector: this.injector });
  }
}
