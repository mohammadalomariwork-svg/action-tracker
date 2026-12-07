import {
  ChangeDetectionStrategy, Component, OnInit, computed, effect, input, output, signal, untracked,
} from '@angular/core';
import { FormsModule } from '@angular/forms';

import {
  GENERAL_MILESTONE_FLAGS_MESSAGE, MilestoneCreate, MilestoneResponse, MilestoneStatus, MilestoneStatusFromApi,
  MilestoneStatusLabels, MilestoneUpdate, NO_PHASE_LABEL, ProjectPhase, ProjectPhaseLabels, toProjectPhase,
} from '../../models/milestone.models';
import { WorkspaceCalendarRules } from '../../../../services/workspace-calendar.service';
import { WorkingDayHintComponent } from '../../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../../shared/components/working-days/working-days.component';
import { ScheduleReasonComponent } from '../../../../shared/components/schedule-reason/schedule-reason.component';
import { nonWorkingDatesMessage } from '../../../../shared/validators/working-day.validator';
import { plannedDatesChanged, scheduleReasonProblem, scheduleReasonValue } from '../../../../shared/utils/schedule-baseline.util';
import { pureShift } from '../project-gantt/gantt-layout.util';

/** Values a new milestone starts with, or the dates a dragged bar proposes for an existing one. */
export interface MilestoneFormInitial {
  name: string;
  sequenceOrder: number;
  phase: ProjectPhase | null;
  plannedStartDate: string;
  plannedDueDate: string;
}

/**
 * The milestone form (WO-2026-11 P-3: extracted from MilestoneSectionComponent's drawer,
 * which still hosts it, and reused by the Gantt's details panel). Fields, the working-day
 * hints (C-3), the frozen-dates hint and the schedule-change reason (P-4b), and the payloads;
 * the host saves. In the Gantt, `movableItemCount` > 0 offers moving the milestone's action
 * items with it when both dates move by the same number of working days (item 7).
 */
@Component({
  selector: 'app-milestone-form',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, WorkingDayHintComponent, WorkingDaysComponent, ScheduleReasonComponent],
  templateUrl: './milestone-form.component.html',
  styleUrl: './milestone-form.component.scss',
})
export class MilestoneFormComponent implements OnInit {
  /** The milestone being edited; null = a new one. */
  readonly milestone = input<MilestoneResponse | null>(null);
  /** A new milestone's values, or the dates a dragged bar proposes. */
  readonly initial = input<Partial<MilestoneFormInitial> | null>(null);
  readonly calendar = input<WorkspaceCalendarRules | null>(null);
  /** P-4b: this caller cannot change the planned dates now (edit only). */
  readonly datesFrozen = input(false);
  /** P-4b: the project has a baseline — a change of planned dates is recorded with a reason. */
  readonly projectHasBaseline = input(false);
  /** Element ids start with this (the List drawer keeps `ms-form`). */
  readonly idPrefix = input('ms-form');
  /** Everything read-only (a caller who cannot change the project's milestones). */
  readonly readOnly = input(false);
  /** Item 7: how many action items would move with the milestone (0 = no option). */
  readonly movableItemCount = input(0);
  /** Item 7: the option starts ticked (after a bar was dragged). */
  readonly moveItemsInitially = input(false);
  /** Show the reason's error under it (after a save attempt). */
  readonly showErrors = input(false);

  /** The planned dates as they are typed (the Gantt redraws the bar). */
  readonly datesChange = output<{ start: string; due: string }>();

  readonly formName = signal('');
  readonly formDescription = signal('');
  readonly formSequenceOrder = signal(1);
  /** WO-2026-11 P-4 (AM-1): optional — null = no phase, the default for a new milestone. */
  readonly formPhase = signal<ProjectPhase | null>(null);
  readonly formPlannedStartDate = signal('');
  readonly formPlannedDueDate = signal('');
  readonly formActualCompletionDate = signal('');
  readonly formIsDeadlineFixed = signal(false);
  readonly formStatus = signal<MilestoneStatus>(MilestoneStatus.NotStarted);
  readonly formCompletionPercentage = signal(0);
  readonly formApproverUserId = signal('');
  /** WO-2026-12 F-1: a gate (a diamond on the Gantt). */
  readonly formIsGate = signal(false);
  /** WO-2026-12 F-1: a key milestone. */
  readonly formIsKeyMilestone = signal(false);
  /** Planned dates the milestone holds now; unchanged dates are never flagged (Q8). */
  readonly originalPlannedStartDate = signal<string | null>(null);
  readonly originalPlannedDueDate = signal<string | null>(null);
  /** P-4b: reason kept with the schedule change. */
  scheduleReason = '';
  /** Item 7: move the milestone's action items with it. */
  readonly moveItems = signal(false);

  private snapshot = '';

  readonly ProjectPhaseLabels = ProjectPhaseLabels;
  readonly NO_PHASE_LABEL = NO_PHASE_LABEL;
  readonly phaseOptions = [
    ProjectPhase.Initiation, ProjectPhase.Planning, ProjectPhase.Execution,
    ProjectPhase.MonitoringAndControlling, ProjectPhase.Closing,
  ];
  readonly MilestoneStatusLabels = MilestoneStatusLabels;
  readonly statusOptions = [
    MilestoneStatus.NotStarted, MilestoneStatus.InProgress, MilestoneStatus.Completed,
    MilestoneStatus.Delayed, MilestoneStatus.Cancelled,
  ];

  readonly editing = computed(() => !!this.milestone());

  /** F-1: the General milestone is never a gate or key milestone (the server refuses it). */
  readonly isGeneral = computed(() => !!this.milestone()?.isGeneral);
  readonly GENERAL_MILESTONE_FLAGS_MESSAGE = GENERAL_MILESTONE_FLAGS_MESSAGE;

  /** P-4: the milestone being edited has frozen planned dates. */
  readonly editDatesFrozen = computed(() => this.datesFrozen() && this.editing());

  /**
   * Item 7: working days both planned dates move by, when they move by the same number
   * (the server's rule for moving the items too) and the option is offered; else null.
   */
  readonly moveShift = computed(() => {
    const start = this.originalPlannedStartDate();
    const due = this.originalPlannedDueDate();
    const rules = this.calendar()?.rules;
    if (!this.editing() || this.movableItemCount() <= 0 || !rules || !start || !due) return null;
    const newStart = this.formPlannedStartDate();
    const newDue = this.formPlannedDueDate();
    if (!newStart || !newDue) return null;
    return pureShift(rules, { start, end: due }, { start: newStart, end: newDue });
  });

  constructor() {
    effect(() => {
      const start = this.formPlannedStartDate();
      const due = this.formPlannedDueDate();
      untracked(() => this.datesChange.emit({ start, due }));
    });
  }

  ngOnInit(): void {
    const m = this.milestone();
    if (m) {
      this.formName.set(m.name);
      this.formDescription.set(m.description ?? '');
      this.formSequenceOrder.set(m.sequenceOrder);
      // P-4: a milestone without a phase stays without one (before, it became Initiation).
      this.formPhase.set(toProjectPhase(m.phase));
      this.formPlannedStartDate.set(m.plannedStartDate?.substring(0, 10) ?? '');
      this.formPlannedDueDate.set(m.plannedDueDate?.substring(0, 10) ?? '');
      this.originalPlannedStartDate.set(this.formPlannedStartDate() || null);
      this.originalPlannedDueDate.set(this.formPlannedDueDate() || null);
      this.formActualCompletionDate.set(m.actualCompletionDate?.substring(0, 10) ?? '');
      this.formIsDeadlineFixed.set(m.isDeadlineFixed);
      this.formStatus.set(MilestoneStatusFromApi[m.status]);
      this.formCompletionPercentage.set(m.completionPercentage);
      this.formApproverUserId.set(m.approverUserId ?? '');
      this.formIsGate.set(!!m.isGate);
      this.formIsKeyMilestone.set(!!m.isKeyMilestone);
    }
    this.snapshot = this.serialize();
    const init = this.initial();
    if (init) {
      if (init.name !== undefined) this.formName.set(init.name);
      if (init.sequenceOrder !== undefined) this.formSequenceOrder.set(init.sequenceOrder);
      if (init.phase !== undefined) this.formPhase.set(init.phase);
      if (init.plannedStartDate !== undefined) this.formPlannedStartDate.set(init.plannedStartDate);
      if (init.plannedDueDate !== undefined) this.formPlannedDueDate.set(init.plannedDueDate);
    }
    this.moveItems.set(this.moveItemsInitially());
  }

  /** Anything differs from what the milestone holds (a new one always counts as changed). */
  isDirty(): boolean {
    return !this.editing() || this.serialize() !== this.snapshot || !!this.scheduleReason.trim();
  }

  /** P-4b: editing a milestone of a baselined project whose planned dates change in this save. */
  editDatesRecorded(): boolean {
    return this.editing() && this.projectHasBaseline() && !this.editDatesFrozen()
      && plannedDatesChanged(
        { start: this.originalPlannedStartDate(), end: this.originalPlannedDueDate() },
        { start: this.formPlannedStartDate(), end: this.formPlannedDueDate() });
  }

  /** The first reason the server would refuse the values for, or null. */
  problem(): string | null {
    if (!this.formName().trim()) return 'Name is required.';
    const start = this.formPlannedStartDate();
    const due = this.formPlannedDueDate();
    if (!start || !due) return 'Planned start and planned due date are required.';
    if (due < start) return 'Planned due date must be on or after the planned start date.';
    const dateProblem = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start date', value: start, original: this.editing() ? this.originalPlannedStartDate() : null },
      { field: 'Planned due date',   value: due,   original: this.editing() ? this.originalPlannedDueDate() : null },
    ]);
    if (dateProblem) return dateProblem;
    if (this.editDatesRecorded()) return scheduleReasonProblem(this.scheduleReason, false);
    if (this.isGeneral() && (this.formIsGate() || this.formIsKeyMilestone())) return GENERAL_MILESTONE_FLAGS_MESSAGE;   // F-1
    return null;
  }

  createPayload(): MilestoneCreate {
    return {
      name: this.formName().trim(),
      description: this.formDescription().trim() || undefined,
      sequenceOrder: this.formSequenceOrder(),
      phase: this.formPhase(),
      plannedStartDate: this.formPlannedStartDate(),
      plannedDueDate: this.formPlannedDueDate(),
      isDeadlineFixed: this.formIsDeadlineFixed(),
      completionPercentage: this.formCompletionPercentage(),
      approverUserId: this.formApproverUserId() || undefined,
      isGate: this.formIsGate(),                 // F-1
      isKeyMilestone: this.formIsKeyMilestone(), // F-1
    };
  }

  updatePayload(): MilestoneUpdate {
    const payload: MilestoneUpdate = {
      name: this.formName().trim(),
      description: this.formDescription().trim() || undefined,
      sequenceOrder: this.formSequenceOrder(),
      phase: this.formPhase(),
      plannedStartDate: this.formPlannedStartDate(),
      plannedDueDate: this.formPlannedDueDate(),
      actualCompletionDate: this.formActualCompletionDate() || undefined,
      isDeadlineFixed: this.formIsDeadlineFixed(),
      status: this.formStatus(),
      completionPercentage: this.formCompletionPercentage(),
      approverUserId: this.formApproverUserId() || undefined,
      scheduleChangeReason: this.editDatesRecorded() ? scheduleReasonValue(this.scheduleReason) : undefined,   // P-4b
      isGate: this.formIsGate(),                 // F-1
      isKeyMilestone: this.formIsKeyMilestone(), // F-1
    };
    if (this.moveShift() !== null && this.moveItems()) payload.moveActionItems = true;   // item 7
    return payload;
  }

  compareNumeric(a: unknown, b: unknown): boolean {
    return +(a as number) === +(b as number);
  }

  /** Null-aware, so "No phase" (null) never matches a number (`+null` is 0). */
  comparePhase(a: unknown, b: unknown): boolean {
    return a == null || b == null ? a == null && b == null : +(a as number) === +(b as number);
  }

  id(name: string): string {
    return `${this.idPrefix()}-${name}`;
  }

  private serialize(): string {
    return JSON.stringify([
      this.formName(), this.formDescription(), this.formSequenceOrder(), this.formPhase(), this.formPlannedStartDate(),
      this.formPlannedDueDate(), this.formActualCompletionDate(), this.formStatus(), this.formCompletionPercentage(),
      this.formIsGate(), this.formIsKeyMilestone(),
    ]);
  }
}
