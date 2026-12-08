import {
  ChangeDetectionStrategy, Component, OnInit, computed, effect, input, output, signal, untracked,
} from '@angular/core';
import { FormsModule } from '@angular/forms';

import {
  ActionItem, ActionItemCreate, ActionItemUpdate, ActionPriority, ActionStatus,
} from '../../../../../core/models/action-item.model';
import { MilestoneResponse } from '../../../models/milestone.models';
import { ProjectResponse } from '../../../models/project.models';
import { PersonOption } from '../../../../../models/project-people.model';
import { WorkspaceCalendarRules } from '../../../../../services/workspace-calendar.service';
import { WorkingDayHintComponent } from '../../../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../../../shared/components/working-days/working-days.component';
import { ScheduleReasonComponent } from '../../../../../shared/components/schedule-reason/schedule-reason.component';
import { ActualDatesFieldsComponent } from '../../../../../shared/components/actual-dates-fields/actual-dates-fields.component';
import { PersonPickerComponent } from '../../../../../shared/components/person-picker/person-picker.component';
import { nonWorkingDatesMessage } from '../../../../../shared/validators/working-day.validator';
import {
  actualDatesPatch, actualDatesProblem, actualEndEditableFor, todayInTimeZone, toDateInput,
} from '../../../../../shared/utils/actual-dates.util';
import { plannedDatesChanged, scheduleReasonProblem, scheduleReasonValue } from '../../../../../shared/utils/schedule-baseline.util';
import { cleanTags, tagsPatch, tagsProblem } from '../../../../../shared/utils/tag-rules.util';
import { withCurrentStatus } from '../../../../../shared/utils/action-enum.util';
import { toActionItemUpdate } from '../../../../../shared/utils/action-item-payload.util';
import { ActionSourceFieldsComponent } from '../../../../../shared/components/action-source-fields/action-source-fields.component';
import {
  ActionSourceForm, actionSourceCreate, actionSourceFormOf, actionSourcePatch, actionSourceProblem, emptyActionSourceForm,
} from '../../../../../shared/utils/action-source.util';

/** What a new item starts with, or the dates a dragged bar proposes for an existing one. */
export interface ItemFormInitial {
  milestoneId: string | null;
  startDate: string | null;
  dueDate: string;
}

const STATUS_OPTIONS = [
  { value: ActionStatus.ToDo,       label: 'To Do' },
  { value: ActionStatus.InProgress, label: 'In Progress' },
  { value: ActionStatus.InReview,   label: 'In Review' },
  { value: ActionStatus.Done,       label: 'Done' },
  { value: ActionStatus.Overdue,    label: 'Overdue' },
];
const PRIORITY_OPTIONS = [
  { value: ActionPriority.Low,      label: 'Low' },
  { value: ActionPriority.Medium,   label: 'Medium' },
  { value: ActionPriority.High,     label: 'High' },
  { value: ActionPriority.Critical, label: 'Critical' },
];

/**
 * The action-item details of the Gantt's panel (WO-2026-11 P-3): built from the shared
 * field components (working-day hints, schedule reason, actual dates, person picker) and the
 * shared payload helpers (`toActionItemUpdate`, `actualDatesPatch`, `tagsPatch`). Create
 * posts the full item; an edit sends only the fields that changed. What may change follows
 * the server's flags, passed in by the panel: `canEditFields` (`canEdit` and not Done),
 * `canEditActual` (A-1: also a Done item's actual dates), `datesFrozen` (`plannedDatesFrozen`).
 * Tags live here (the panel shows them on their own tab) and are saved with the item.
 */
@Component({
  selector: 'app-gantt-item-form',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule, WorkingDayHintComponent, WorkingDaysComponent, ScheduleReasonComponent, ActualDatesFieldsComponent, PersonPickerComponent,
    ActionSourceFieldsComponent,
  ],
  templateUrl: './gantt-item-form.component.html',
  styleUrl: './gantt-item-form.component.scss',
})
export class GanttItemFormComponent implements OnInit {
  /** The item being edited; null = a new one. */
  readonly item = input<ActionItem | null>(null);
  readonly initial = input<ItemFormInitial | null>(null);
  readonly project = input.required<ProjectResponse>();
  readonly milestones = input<MilestoneResponse[]>([]);
  readonly calendar = input<WorkspaceCalendarRules | null>(null);
  /** Assignees to choose from (`GET /projects/:id/assignable-users`); the item's own are kept. */
  readonly assignableUsers = input<PersonOption[] | null>(null);
  readonly canEditFields = input(true);
  readonly canEditActual = input(false);
  /** P-4b: this caller cannot change the item's planned dates (they may request a change). */
  readonly datesFrozen = input(false);
  readonly showErrors = input(false);
  readonly idPrefix = input('gi');

  /** The planned dates as they are typed (the Gantt redraws the bar). */
  readonly datesChange = output<{ start: string | null; due: string }>();

  readonly title = signal('');
  readonly description = signal('');
  readonly milestoneId = signal<string | null>(null);
  readonly priority = signal<ActionPriority>(ActionPriority.Medium);
  readonly status = signal<ActionStatus>(ActionStatus.ToDo);
  readonly progress = signal(0);
  readonly assignees = signal<PersonOption[]>([]);
  readonly startDate = signal('');
  readonly dueDate = signal('');
  readonly actualStart = signal('');
  readonly actualEnd = signal('');
  /** Tag names (A-5), shown on the panel's Tags tab; saved with the item. */
  readonly tags = signal<string[]>([]);
  /**
   * Source, reference and source date (WO-2026-12 F-5). A new item in a named milestone starts as
   * Project milestone (none / General: Manual) and follows the milestone choice until the user
   * picks a source.
   */
  readonly source = signal(emptyActionSourceForm().source);
  readonly sourceReference = signal('');
  readonly sourceDate = signal('');
  private sourceChosen = false;
  private originalSource: ActionSourceForm = emptyActionSourceForm();
  scheduleReason = '';

  private originalTags: string[] = [];
  private snapshot = '';

  /** A Deferred or Cancelled item keeps its own status. */
  readonly statusOptions = computed(() => withCurrentStatus(STATUS_OPTIONS, this.item()?.statusCode));
  readonly PRIORITY_OPTIONS = PRIORITY_OPTIONS;

  readonly editing = computed(() => !!this.item());
  readonly today = computed(() => todayInTimeZone(this.calendar()?.calendar.timeZoneId));
  readonly originalStart = computed(() => toDay(this.item()?.startDate));
  readonly originalDue = computed(() => toDay(this.item()?.dueDate));
  /** The planned-date inputs are read-only: no field rights, or frozen for this caller. */
  readonly datesLocked = computed(() => !this.canEditFields() || (this.editing() && this.datesFrozen()));
  readonly actualEndEditable = computed(() => actualEndEditableFor(this.status(), this.item()?.isStandalone));

  /** The assignee choices: the project's pool plus whoever is assigned now. */
  readonly assigneeOptions = computed(() => {
    const pool = this.assignableUsers() ?? [];
    const current = (this.item()?.assignees ?? []).map(a => ({ userId: a.userId, fullName: a.fullName, email: a.email }));
    const seen = new Set(pool.map(p => p.userId));
    return [...pool, ...current.filter(c => !seen.has(c.userId))];
  });

  constructor() {
    effect(() => {
      const start = this.startDate() || null;
      const due = this.dueDate();
      untracked(() => this.datesChange.emit({ start, due }));
    });
    // F-5: a new item's default source follows its milestone until a source is chosen.
    effect(() => {
      const milestoneId = this.milestoneId();
      const named = !!milestoneId && this.milestones().some(m => m.id === milestoneId && !m.isGeneral);
      untracked(() => {
        if (!this.editing() && !this.sourceChosen) this.source.set(emptyActionSourceForm(named).source);
      });
    });
  }

  /** The user picked a source: it no longer follows the milestone. */
  chooseSource(value: ActionSourceForm['source']): void {
    this.sourceChosen = true;
    this.source.set(value);
  }

  sourceForm(): ActionSourceForm {
    return { source: this.source(), reference: this.sourceReference(), date: this.sourceDate() };
  }

  originalSourceDate(): string {
    return this.originalSource.date;
  }

  ngOnInit(): void {
    const ai = this.item();
    if (ai) {
      this.title.set(ai.title);
      this.description.set(ai.description ?? '');
      this.milestoneId.set(ai.milestoneId);
      this.priority.set(ai.priorityCode);
      this.status.set(ai.statusCode);
      this.progress.set(ai.progress ?? 0);
      this.assignees.set(ai.assignees.map(a => ({ userId: a.userId, fullName: a.fullName, email: a.email })));
      this.startDate.set(toDay(ai.startDate) ?? '');
      this.dueDate.set(toDay(ai.dueDate) ?? '');
      this.actualStart.set(toDateInput(ai.actualStartDate));
      this.actualEnd.set(toDateInput(ai.actualEndDate));
      this.originalTags = (ai.tags ?? []).map(t => t.name);
      this.tags.set([...this.originalTags]);
      this.originalSource = actionSourceFormOf(ai);
      this.source.set(this.originalSource.source);
      this.sourceReference.set(this.originalSource.reference);
      this.sourceDate.set(this.originalSource.date);
    }
    this.snapshot = this.serialize();
    const init = this.initial();
    if (init) {
      if (!ai) this.milestoneId.set(init.milestoneId);
      this.startDate.set(init.startDate ?? '');
      this.dueDate.set(init.dueDate);
    }
  }

  isDirty(): boolean {
    return !this.editing() || this.serialize() !== this.snapshot || !!this.scheduleReason.trim();
  }

  /** P-4b: the item's project has a baseline and this save changes its planned dates (recorded). */
  datesRecorded(): boolean {
    return this.editing() && !!this.project().hasBaseline && !this.datesLocked()
      && plannedDatesChanged({ start: this.originalStart(), end: this.originalDue() }, { start: this.startDate(), end: this.dueDate() });
  }

  /** The first reason the save would be refused for, or null. */
  problem(): string | null {
    if (this.canEditFields()) {
      if (!this.title().trim()) return 'Title is required.';
      if (this.assignees().length === 0) return 'At least one assignee is required.';
      if (!this.dueDate()) return 'Planned end is required.';
      if (this.startDate() && this.dueDate() < this.startDate()) return 'Planned end cannot be before planned start.';
      const dateProblem = nonWorkingDatesMessage(this.calendar(), [
        { field: 'Planned start', value: this.startDate(), original: this.editing() ? this.originalStart() : null },
        { field: 'Planned end',   value: this.dueDate(),   original: this.editing() ? this.originalDue() : null },
      ]);
      if (dateProblem) return dateProblem;
      const tagProblem = tagsProblem(this.tags());
      if (tagProblem) return tagProblem;
      const sourceProblem = actionSourceProblem(this.sourceForm(), this.today(), this.originalSource.date);
      if (sourceProblem) return sourceProblem;
      if (this.datesRecorded()) {
        const reason = scheduleReasonProblem(this.scheduleReason, false);
        if (reason) return reason;
      }
    }
    if (this.editing() && this.canEditActual()) {
      const actual = actualDatesProblem({
        start: this.actualStart(), end: this.actualEndEditable() ? this.actualEnd() : '',
        doneAfterSave: this.status() === ActionStatus.Done, today: this.today(),
      });
      if (actual) return actual;
    }
    return null;
  }

  /** POST /api/action-items: no milestone = the project's General milestone (the server places it). */
  createPayload(): ActionItemCreate {
    const prj = this.project();
    const tags = cleanTags(this.tags());
    return {
      title: this.title().trim(),
      description: this.description().trim(),
      workspaceId: prj.workspaceId,
      projectId: prj.id,
      milestoneId: this.milestoneId() || undefined,
      isStandalone: false,
      assigneeIds: this.assignees().map(a => a.userId),
      priority: this.priority(),
      status: ActionStatus.ToDo,
      startDate: this.startDate() || null,
      dueDate: this.dueDate(),
      progress: 0,
      ...(tags.length ? { tags } : {}),
      ...actionSourceCreate(this.sourceForm()),   // F-5
    };
  }

  /** PUT /api/action-items/{id}: only what changed (an empty object = nothing to save). */
  updatePayload(): ActionItemUpdate {
    const ai = this.item()!;
    const patch: ActionItemUpdate = {};
    if (this.canEditFields()) {
      if (this.title().trim() !== ai.title) patch.title = this.title().trim();
      if (this.description().trim() !== (ai.description ?? '').trim()) patch.description = this.description().trim();
      if ((this.milestoneId() ?? null) !== (ai.milestoneId ?? null) && this.milestoneId()) patch.milestoneId = this.milestoneId()!;
      if (this.priority() !== ai.priorityCode) patch.priority = this.priority();
      if (this.status() !== ai.statusCode) patch.status = this.status();
      if (+this.progress() !== (ai.progress ?? 0)) patch.progress = +this.progress();
      const ids = this.assignees().map(a => a.userId).sort();
      const before = ai.assignees.map(a => a.userId).sort();
      if (ids.join('|') !== before.join('|')) patch.assigneeIds = this.assignees().map(a => a.userId);
      if (!this.datesLocked()) {
        if ((this.startDate() || null) !== this.originalStart()) patch.startDate = this.startDate() || null;
        if (this.dueDate() !== this.originalDue()) patch.dueDate = this.dueDate();
        if (this.datesRecorded()) {
          const reason = scheduleReasonValue(this.scheduleReason);
          if (reason) patch.scheduleChangeReason = reason;
        }
      }
      const tags = tagsPatch(this.originalTags, this.tags());
      if (tags) patch.tags = tags;
      Object.assign(patch, actionSourcePatch(this.originalSource, this.sourceForm()));   // F-5: only what changed
    }
    if (this.canEditActual()) {
      Object.assign(patch, actualDatesPatch(
        { start: ai.actualStartDate, end: ai.actualEndDate },
        { start: this.actualStart(), end: this.actualEnd() },
        this.actualEndEditable()));
    }
    return toActionItemUpdate(patch);
  }

  /** A Done status sets the progress to 100, as the action page does. */
  onStatusChange(value: ActionStatus): void {
    this.status.set(+value as ActionStatus);
    if (+value === ActionStatus.Done) this.progress.set(100);
  }

  compareNumeric(a: unknown, b: unknown): boolean {
    return +(a as number) === +(b as number);
  }

  id(name: string): string {
    return `${this.idPrefix()}-${name}`;
  }

  private serialize(): string {
    return JSON.stringify([
      this.title(), this.description(), this.milestoneId(), this.priority(), this.status(), +this.progress(),
      this.assignees().map(a => a.userId).sort(), this.startDate(), this.dueDate(), this.actualStart(), this.actualEnd(),
      cleanTags(this.tags()), this.source(), this.sourceReference().trim(), this.sourceDate(),
    ]);
  }
}

function toDay(value: string | null | undefined): string | null {
  return value ? value.slice(0, 10) : null;
}
