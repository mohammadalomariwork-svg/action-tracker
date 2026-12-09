import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';

import {
  DashboardContextSettings, DashboardDataContext, DashboardDepartmentTab, DashboardFilterBar, DashboardWorkspaceOption,
} from '../../../models/dashboard-widget.model';
import {
  DEFAULT_PERIOD, NAMED_PERIODS, PERIOD_LABEL, RAGS, dayWords, periodRange, rangePeriod,
} from '../../../shared/utils/dashboard-context.util';
import { DashboardAddress } from './dashboard-address';

/** One department button: "All departments" (key null) or a tab. */
interface DepartmentButton {
  key: string | null;
  name: string;
}

/** No filter-bar control switched on: a dashboard without the F-8 context. */
const NO_CONTROLS: DashboardFilterBar = { departments: false, projectType: false, rag: false, period: false };

/**
 * The dashboard's filter bar (WO-2026-12 F-8): department tabs — "All departments" (not on a dashboard that requires
 * a department), the office root's child units holding a project the viewer sees, then "Other" —, the Type, RAG and
 * Period filters the dashboard switches on, and "Data as of" with Refresh. It only reports choices; the page writes
 * them into the address and loads once.
 *
 * WO-2026-15 DB-1: the workspace, first, on every dashboard that offers one (`settings` null = a dashboard without the
 * context: the workspace alone) — a selector with "All workspaces" first when two or more are offered, the workspace
 * named as text when there is exactly one.
 *
 * Keyboard: the department buttons are one stop (Tab), the arrow keys, Home and End move between them, Enter or
 * Space chooses.
 */
@Component({
  selector: 'app-dashboard-filter-bar',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, NgTemplateOutlet],
  templateUrl: './dashboard-filter-bar.component.html',
  styleUrl: './dashboard-filter-bar.component.scss',
})
export class DashboardFilterBarComponent {
  /** The dashboard's context settings; null = it does not use the context (only the workspace is shown). */
  readonly settings   = input<DashboardContextSettings | null>(null);
  /** What the dashboard offers to narrow to (the answer's `workspaces`). */
  readonly workspaces = input<readonly DashboardWorkspaceOption[]>([]);
  /** The chosen one; '' = all. */
  readonly workspaceId = input('');
  /** The context of the last answer; null before the first one. */
  readonly context    = input<DashboardDataContext | null>(null);
  readonly values     = input.required<DashboardAddress>();
  readonly refreshing = input(false);

  /** A workspace chosen; '' = "All workspaces". */
  readonly workspace   = output<string>();
  readonly department  = output<string | null>();
  readonly projectType = output<string | null>();
  readonly rag         = output<string | null>();
  readonly period      = output<string | null>();
  readonly refresh     = output<void>();

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly bar = computed(() => this.settings()?.filterBar ?? NO_CONTROLS);

  /** Exactly one workspace on offer: named, not chosen. */
  readonly onlyWorkspace = computed(() => this.workspaces().length === 1 ? this.workspaces()[0] : null);

  readonly showDepartments = computed(() => this.bar().departments && this.buttons().length > 0);

  /** The workspace narrows the departments, so it stands above their tabs; otherwise it opens the filter row. */
  readonly workspacesAbove = computed(() => this.showDepartments() && this.workspaces().length > 0);

  readonly buttons = computed<DepartmentButton[]>(() => {
    const tabs: DashboardDepartmentTab[] = this.context()?.departments ?? [];
    const all: DepartmentButton[] = this.settings()?.requires === 'department' ? [] : [{ key: null, name: 'All departments' }];
    return [...all, ...tabs.map(t => ({ key: t.key, name: t.name }))];
  });

  /** The button that is chosen: the address's department when it is a tab, "All" when none is asked for. */
  readonly chosenKey = computed(() => this.values().dept ?? null);

  /** The button the Tab key reaches (roving tabindex): the chosen one, else the first. */
  readonly stopIndex = computed(() => {
    const index = this.buttons().findIndex(b => b.key === this.chosenKey());
    return index < 0 ? 0 : index;
  });

  // ── Type, RAG ─────────────────────────────────────────────
  readonly types = [{ value: 'Strategic', label: 'Strategic' }, { value: 'Operational', label: 'Operational' }];
  readonly rags = RAGS;

  // ── Period ────────────────────────────────────────────────
  readonly namedPeriods = NAMED_PERIODS;
  readonly periodLabel = PERIOD_LABEL;

  /** The select's value: a named period, or `custom` for a range of days. */
  readonly periodChoice = linkedSignal<string>(() => {
    const value = this.values().period;
    return !value ? DEFAULT_PERIOD : (NAMED_PERIODS as readonly string[]).includes(value) ? value : 'custom';
  });

  /** The custom range's two days: the address's range, else the days of the period shown. */
  readonly rangeFrom = linkedSignal(() => periodRange(this.values().period)?.from ?? this.context()?.periodFrom ?? '');
  readonly rangeTo   = linkedSignal(() => periodRange(this.values().period)?.to ?? this.context()?.periodTo ?? '');
  readonly rangeError = signal<string | null>(null);

  /** The days of the period the figures are for, as words (from the answer: the server resolves "this quarter"). */
  readonly periodDays = computed(() => {
    const c = this.context();
    return c ? `${dayWords(c.periodFrom)} – ${dayWords(c.periodTo)}` : '';
  });

  chooseWorkspace(id: string): void {
    if (id !== this.workspaceId()) this.workspace.emit(id);
  }

  chooseDepartment(key: string | null): void {
    if (key !== this.chosenKey()) this.department.emit(key);
  }

  onDepartmentKey(event: KeyboardEvent, index: number): void {
    const count = this.buttons().length;
    const next = event.key === 'ArrowRight' || event.key === 'ArrowDown' ? (index + 1) % count
      : event.key === 'ArrowLeft' || event.key === 'ArrowUp' ? (index - 1 + count) % count
      : event.key === 'Home' ? 0
      : event.key === 'End' ? count - 1
      : -1;
    if (next < 0) return;
    event.preventDefault();
    this.host.nativeElement.querySelectorAll<HTMLButtonElement>('.fb-dept')[next]?.focus();
  }

  choosePeriod(value: string): void {
    this.periodChoice.set(value);
    this.rangeError.set(null);
    if (value === 'custom') return;   // the two days and Apply follow
    const current = this.values().period ?? DEFAULT_PERIOD;
    if (value !== current) this.period.emit(value === DEFAULT_PERIOD ? null : value);
  }

  applyRange(): void {
    const parsed = rangePeriod(this.rangeFrom(), this.rangeTo());
    this.rangeError.set(parsed.problem);
    if (parsed.problem === null && parsed.value !== this.values().period) this.period.emit(parsed.value);
  }
}
