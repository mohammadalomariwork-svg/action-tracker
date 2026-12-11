import {
  ChangeDetectionStrategy, Component, DestroyRef, Injector, afterNextRender, computed, effect, inject, signal,
  untracked, viewChild,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { Subscription, forkJoin } from 'rxjs';

import { showErrorHere } from '../../../../core/http/server-reason';
import { ActionPriority } from '../../../../core/models/action-item.model';
import { DocumentService } from '../../../../core/services/document.service';
import {
  MeetingConvertRow, MeetingReview, MeetingReviewAction, MeetingReviewActionUpdate, ProjectMeetingAction,
  ProjectMeetingDetail,
} from '../../../../models/project-meeting.model';
import { PersonOption } from '../../../../models/project-people.model';
import { ProjectMeetingService } from '../../../../services/project-meeting.service';
import { injectWorkspaceCalendar } from '../../../../services/workspace-calendar.service';
import { BreadcrumbComponent, BreadcrumbItem } from '../../../../shared/components/breadcrumb/breadcrumb.component';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PersonPickerComponent } from '../../../../shared/components/person-picker/person-picker.component';
import { PriorityBadgeComponent } from '../../../../shared/components/priority-badge/priority-badge.component';
import { WorkingDayHintComponent } from '../../../../shared/components/working-day-hint/working-day-hint.component';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import { toActionPriority } from '../../../../shared/utils/action-enum.util';
import { userListOptions } from '../../../../shared/utils/project-people.util';
import { meetingDayLabel, meetingStatusLabel } from '../../../../shared/utils/project-meeting-rules.util';
import { nonWorkingDatesMessage } from '../../../../shared/validators/working-day.validator';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { LeaveGuarded } from '../../../admin/dashboards/unsaved-changes.guard';
import { ProjectResponse } from '../../models/project.models';
import { ProjectService } from '../../services/project.service';
import {
  OUTSIDE_POOL_NAME, RowDraft, ReviewFilter, convertReason, draftChanged, draftOf, needsText, rowName, toActionUpdate,
} from './meeting-review.util';

/** The action forms' priority choices (each form keeps its own list — CM-2, the action form). */
const PRIORITIES: { value: ActionPriority; label: string }[] = [
  { value: ActionPriority.Critical, label: 'Critical' },
  { value: ActionPriority.High, label: 'High' },
  { value: ActionPriority.Medium, label: 'Medium' },
  { value: ActionPriority.Low, label: 'Low' },
];

type LoadState = 'loading' | 'ready' | 'notFound' | 'failed';

/** The meeting's own fields while the reviewer edits them. */
interface MeetingDraft { title: string; meetingNumber: string; meetingDate: string }

/**
 * Review and convert of one meeting read from minutes (WO-2026-14 MM-5, over the MM-3 API) — its
 * own route under the project, `/projects/:projectId/meetings/:meetingId`, like a milestone or a
 * risk: a meeting with 150 proposed actions keeps the page's width and scroll, and a notification,
 * an action item ("From meeting") or a bookmark can link to it.
 *
 * Who sees what: everyone who sees the project reads the meeting (`GET …/meetings/{id}`); whoever
 * manages it and holds `Projects.Edit` gets the review (`GET …/review`), whose flags decide every
 * control — `canEdit` (meeting fields, a row, skip / restore), `canConvert` (ticking and Create,
 * also behind `ActionItems.Create`), `canComplete`, `canReopen`. Nothing is decided here: a row is
 * ticked only while the server says it is not blocked, and the server's sentences say why.
 *
 * **A suggestion is not an assignment.** The owner matcher's people are offered ("Use suggestion"
 * in the editor, "Confirm" on the row), but a row is assigned only once it is saved with the people
 * the reviewer confirmed (`PUT …/actions/{id}`); only saved rows are sent to convert, and Create is
 * disabled while any row has unsaved changes.
 *
 * **Nothing is created without the confirm dialog.** Convert sends only the ticked rows still
 * proposed, so after a partial success a second press creates only what is left. A refused row
 * shows the server's reason once, on the row (the answer is 200 — no toast); a refused request
 * (no date, finished, no right) is claimed with `showErrorHere` and shown beside Create.
 *
 * Text from the minutes is bound as characters only, with `dir="auto"` — never as HTML.
 */
@Component({
  selector: 'app-meeting-review',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe, RouterLink, BreadcrumbComponent, ConfirmDialogComponent, PersonPickerComponent, PriorityBadgeComponent,
    WorkingDayHintComponent, HasPermissionDirective,
  ],
  templateUrl: './meeting-review.component.html',
  styleUrl: './meeting-review.component.scss',
  host: { '(window:beforeunload)': 'onBeforeUnload($event)' },
})
export class MeetingReviewComponent implements LeaveGuarded {
  private readonly route = inject(ActivatedRoute);
  private readonly meetings = inject(ProjectMeetingService);
  private readonly projects = inject(ProjectService);
  private readonly documents = inject(DocumentService);
  private readonly permState = inject(PermissionStateService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);

  protected readonly priorities = PRIORITIES;

  readonly projectId = signal('');
  readonly meetingId = signal('');
  readonly state = signal<LoadState>('loading');
  readonly project = signal<ProjectResponse | null>(null);
  readonly detail = signal<ProjectMeetingDetail | null>(null);
  readonly review = signal<MeetingReview | null>(null);
  /** The review could not be read (refused or failed): the meeting is shown read-only with this reason. */
  readonly reviewProblem = signal<string | null>(null);
  private reviewRequested = false;
  private loadSub?: Subscription;

  private readonly permissions = toSignal(this.permState.permissions$, { initialValue: [] });
  readonly canEditPerm = computed(() => { this.permissions(); return this.permState.hasPermission('Projects', 'Edit'); });
  readonly canCreatePerm = computed(() => { this.permissions(); return this.permState.hasPermission('ActionItems', 'Create'); });

  /** The review is asked for only by whoever manages the project and holds `Projects.Edit`, once the minutes are read. */
  private readonly wantsReview = computed(() => {
    const d = this.detail();
    return !!d && (d.status === 'readyForReview' || d.status === 'completed')
      && !!this.project()?.canManage && this.canEditPerm();
  });

  /** The project's calendar — read only while rows can be edited (through the project for a role-only caller). */
  protected readonly calendar = injectWorkspaceCalendar(
    () => this.review()?.canEdit ? this.project()?.workspaceId : null,
    () => {
      const p = this.project();
      return this.review()?.canEdit && p && !p.canOpenWorkspace ? p.id : null;
    },
  );

  readonly breadcrumbs = computed<BreadcrumbItem[]>(() => {
    const p = this.project();
    const pid = this.projectId();
    return [
      { label: 'Projects', route: '/projects/my' },
      { label: p?.name ?? 'Project', route: `/projects/${pid}` },
      { label: 'Meetings', route: `/projects/${pid}`, queryParams: { view: 'meetings' } },
      { label: this.detail()?.title || 'Meeting' },
    ];
  });

  // ── Rows ──────────────────────────────────────────────────────────────────────────────────────

  /** The rows as the review shows them (manager), else as the meeting lists them (reader). */
  readonly reviewRows = computed<MeetingReviewAction[]>(() => this.review()?.actions ?? []);
  readonly readRows = computed<ProjectMeetingAction[]>(() => this.review() ? [] : this.detail()?.actions ?? []);

  readonly filter = signal<ReviewFilter>('all');
  readonly shownRows = computed(() => {
    const f = this.filter();
    const rows = this.reviewRows();
    switch (f) {
      case 'proposed': return rows.filter(a => a.state === 'proposed');
      case 'attention': return rows.filter(a => a.state === 'proposed' && (a.flags.blocked || !!this.reasonFor(a)));
      case 'created': return rows.filter(a => a.state === 'created');
      case 'skipped': return rows.filter(a => a.state === 'skipped');
      default: return rows;
    }
  });

  /** The pool as picker options, and per row the minutes' candidates first. */
  private readonly poolOptions = computed<PersonOption[]>(() => userListOptions(this.review()?.assignableUsers));
  private readonly poolNames = computed(() => new Map(this.poolOptions().map(o => [o.userId, o.fullName])));

  /** Open row editors, by row id (several may be open at once). */
  readonly drafts = signal<ReadonlyMap<string, RowDraft>>(new Map());
  /** A refused or failed row write, shown in that row's editor or on the row. */
  readonly rowErrors = signal<ReadonlyMap<string, string>>(new Map());
  /** The last convert's answer per row (shown once, in place). */
  readonly results = signal<ReadonlyMap<string, MeetingConvertRow>>(new Map());
  /** The rows the reviewer ticked (only rows the server lets be ticked are kept). */
  readonly ticked = signal<ReadonlySet<string>>(new Set());
  readonly busyRow = signal<string | null>(null);

  readonly dirtyRowIds = computed(() => {
    const rows = new Map(this.reviewRows().map(a => [a.id, a]));
    const out: string[] = [];
    for (const [id, d] of this.drafts()) {
      const a = rows.get(id);
      if (a && draftChanged(a, d)) out.push(id);
    }
    return out;
  });

  /** A row can be ticked: the server's flags (convert allowed, still proposed, not blocked) and no unsaved changes. */
  canTick(a: MeetingReviewAction): boolean {
    return !!this.review()?.canConvert && this.canCreatePerm() && this.canEditPerm()
      && a.state === 'proposed' && !a.flags.blocked && !this.dirtyRowIds().includes(a.id);
  }

  /** What Create sends: ticked rows that are still proposed and tickable — never a created one again. */
  readonly toCreate = computed(() => this.reviewRows().filter(a => this.ticked().has(a.id) && this.canTick(a)));

  // ── Meeting fields ────────────────────────────────────────────────────────────────────────────
  readonly meetingDraft = signal<MeetingDraft | null>(null);
  readonly meetingError = signal<string | null>(null);
  readonly meetingSaving = signal(false);
  readonly meetingDirty = computed(() => {
    const d = this.meetingDraft();
    const r = this.review();
    return !!d && !!r && (d.title !== r.title || d.meetingNumber !== (r.meetingNumber ?? '') || d.meetingDate !== (r.meetingDate ?? ''));
  });

  // ── Convert / finish ──────────────────────────────────────────────────────────────────────────
  readonly converting = signal(false);
  readonly convertError = signal<string | null>(null);
  readonly finishing = signal(false);
  readonly finishError = signal<string | null>(null);
  readonly announcement = signal('');
  /** How many the confirm dialog names (fixed when it opens). */
  readonly confirmCount = signal(0);
  private confirmIds: string[] = [];

  readonly createBlockedReason = computed(() => {
    const r = this.review();
    if (!r) return null;
    if (r.sourceDateProblem) return r.sourceDateProblem;
    if (this.dirtyRowIds().length || this.meetingDirty()) return 'Save or cancel your changes first: only saved rows are created.';
    return null;
  });

  private readonly convertDialog = viewChild<ConfirmDialogComponent>('convertDialog');
  private readonly finishDialog = viewChild<ConfirmDialogComponent>('finishDialog');
  private readonly leaveDialog = viewChild<ConfirmDialogComponent>('leaveDialog');
  private leaveAnswer?: (leave: boolean, dismissed?: boolean) => void;

  readonly convertMessage = computed(() => {
    const n = this.confirmCount();
    const r = this.review();
    const p = this.project();
    const what = n === 1 ? 'one action item' : `${n} action items`;
    return `Create ${what} in ${p?.name ?? 'this project'} from this meeting? `
      + `${n === 1 ? 'It' : 'Each'} carries the source "${r?.sourceReference ?? 'MoM'}", and its assignees are notified.`;
  });
  readonly finishMessage = computed(() => {
    const left = this.review()?.proposedCount ?? 0;
    return left
      ? `Finish the review? The ${left === 1 ? 'proposed action left is' : `${left} proposed actions left are`} marked skipped. A finished review can be re-opened.`
      : 'Finish the review? A finished review can be re-opened.';
  });

  constructor() {
    this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      this.projectId.set(params.get('projectId') ?? '');
      this.meetingId.set(params.get('meetingId') ?? '');
      this.load();
    });
    effect(() => {
      if (!this.wantsReview()) return;
      untracked(() => {
        if (this.reviewRequested) return;
        this.reviewRequested = true;
        this.loadReview(true);
      });
    });
  }

  // ── Loading ───────────────────────────────────────────────────────────────────────────────────

  load(): void {
    this.loadSub?.unsubscribe();
    this.state.set('loading');
    this.review.set(null);
    this.reviewProblem.set(null);
    this.reviewRequested = false;
    this.drafts.set(new Map());
    this.results.set(new Map());
    this.rowErrors.set(new Map());
    this.ticked.set(new Set());
    this.loadSub = forkJoin({
      project: this.projects.getById(this.projectId()),
      detail: this.meetings.get(this.projectId(), this.meetingId()),
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: ({ project, detail }) => {
        if (!project.data || !detail.data) { this.state.set('notFound'); return; }
        this.project.set(project.data);
        this.detail.set(detail.data);
        this.state.set('ready');
      },
      error: err => {
        // A hidden project or meeting is answered like a made-up id: one sentence, no toast.
        showErrorHere(err);
        this.state.set(err?.status === 404 ? 'notFound' : 'failed');
      },
    });
  }

  private loadReview(first: boolean): void {
    this.meetings.review(this.projectId(), this.meetingId()).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        if (!res.data) return;
        this.setReview(res.data, first);
      },
      error: err => {
        this.reviewProblem.set(showErrorHere(err) ?? 'The review could not be loaded. The meeting is shown read-only.');
      },
    });
  }

  /** A fresh review from the server: rows that cannot be ticked any more are dropped from the ticks. */
  private setReview(r: MeetingReview, first = false): void {
    this.review.set(r);
    if (first) this.ticked.set(new Set(r.actions.filter(a => a.startsTicked).map(a => a.id)));
    else this.ticked.update(t => new Set([...t].filter(id => r.actions.some(a => a.id === id && a.state === 'proposed'))));
    this.detail.update(d => d ? { ...d, title: r.title, meetingNumber: r.meetingNumber, meetingDate: r.meetingDate, status: r.status } : d);
  }

  // ── Row helpers for the template ──────────────────────────────────────────────────────────────

  rowName(a: ProjectMeetingAction): string { return rowName(a); }
  needsText(a: MeetingReviewAction): string | null { return a.state === 'proposed' ? needsText(a.flags) : null; }
  reasonFor(a: MeetingReviewAction): string | null { return convertReason(a, this.results().get(a.id)); }
  draftFor(id: string): RowDraft | undefined { return this.drafts().get(id); }
  /** The row's editor holds a change the server does not have (an editor merely open does not count). */
  isDirty(id: string): boolean { return this.dirtyRowIds().includes(id); }
  rowError(id: string): string | null { return this.rowErrors().get(id) ?? null; }
  isTicked(id: string): boolean { return this.ticked().has(id); }
  dayLabel(value: string | null | undefined): string | null { return meetingDayLabel(value); }
  statusLabel(): string { return meetingStatusLabel(this.detail()?.status ?? ''); }
  nameOf(userId: string): string { return this.poolNames().get(userId) ?? OUTSIDE_POOL_NAME; }
  milestoneLabel(id: string | null | undefined): string | null {
    if (!id) return null;
    const m = this.review()?.milestones.find(x => x.id === id);
    return m ? `${m.milestoneCode} ${m.name}` : null;
  }
  /** The suggestion differs from what is saved: offer to confirm it. */
  hasOpenSuggestion(a: MeetingReviewAction): boolean {
    const s = a.suggestedAssigneeIds;
    return a.state === 'proposed' && s.length > 0
      && (s.length !== a.assigneeIds.length || s.some(id => !a.assigneeIds.includes(id)));
  }
  suggestionNames(a: MeetingReviewAction): string { return a.suggestedAssigneeIds.map(id => this.nameOf(id)).join(', '); }
  optionsFor(a: MeetingReviewAction): PersonOption[] {
    const pool = this.poolOptions();
    const first = new Set(a.ownerSuggestions.flatMap(s => s.users.map(u => u.userId)));
    if (!first.size) return pool;
    return [...pool.filter(o => first.has(o.userId)), ...pool.filter(o => !first.has(o.userId))];
  }
  priorityOf(a: ProjectMeetingAction): ActionPriority { return toActionPriority(a.priority) ?? ActionPriority.Medium; }
  trackId(_: number, a: { id: string }): string { return a.id; }

  setFilter(value: string): void {
    this.filter.set((['all', 'proposed', 'attention', 'created', 'skipped'] as const).find(v => v === value) ?? 'all');
  }

  // ── Ticking ───────────────────────────────────────────────────────────────────────────────────

  toggleTick(a: MeetingReviewAction, on: boolean): void {
    if (on && !this.canTick(a)) return;
    this.ticked.update(t => {
      const next = new Set(t);
      if (on) next.add(a.id); else next.delete(a.id);
      return next;
    });
  }

  tickAllReady(): void {
    const ready = this.reviewRows().filter(a => this.canTick(a)).map(a => a.id);
    this.ticked.set(new Set(ready));
    this.say(`${ready.length} ticked.`);
  }

  untickAll(): void {
    this.ticked.set(new Set());
    this.say('Nothing ticked.');
  }

  // ── Row editor ────────────────────────────────────────────────────────────────────────────────

  openEditor(a: MeetingReviewAction): void {
    this.drafts.update(m => new Map(m).set(a.id, draftOf(a, this.poolOptions())));
    this.clearRowError(a.id);
    afterNextRender(() => document.getElementById(`mr-title-${a.id}`)?.focus(), { injector: this.injector });
  }

  patchDraft(id: string, patch: Partial<RowDraft>): void {
    const d = this.drafts().get(id);
    if (!d) return;
    this.drafts.update(m => new Map(m).set(id, { ...d, ...patch }));
  }

  /** "Use suggestion" in the editor: puts the minutes' people in the picker — saved only with Save. */
  useSuggestion(a: MeetingReviewAction): void {
    const options = this.poolOptions();
    const people = a.suggestedAssigneeIds.map(id => options.find(o => o.userId === id)).filter((o): o is PersonOption => !!o);
    this.patchDraft(a.id, { assignees: people });
  }

  cancelEditor(a: MeetingReviewAction): void {
    this.drafts.update(m => { const n = new Map(m); n.delete(a.id); return n; });
    this.clearRowError(a.id);
    this.focusLater(`mr-edit-${a.id}`);
  }

  saveRow(a: MeetingReviewAction): void {
    const d = this.drafts().get(a.id);
    const r = this.review();
    if (!d || !r || this.busyRow()) return;
    // The action forms' working-day rule (C-3), on changed dates only; the server decides the rest.
    const dates = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start', value: d.plannedStart || null, original: a.plannedStart ?? null },
      { field: 'Planned end', value: d.plannedEnd || null, original: a.plannedEnd ?? null },
    ]);
    if (dates) {
      this.setRowError(a.id, dates);
      this.focusLater(`mr-row-error-${a.id}`);
      return;
    }
    this.write(a.id, this.meetings.updateAction(this.projectId(), this.meetingId(), a.id, toActionUpdate(d)), saved => {
      this.drafts.update(m => { const n = new Map(m); n.delete(a.id); return n; });
      this.results.update(m => { const n = new Map(m); n.delete(a.id); return n; });
      const row = saved.actions.find(x => x.id === a.id);
      if (row) this.toggleTick(row, row.startsTicked);
      this.say(`${rowName(a)} saved.`);
      this.focusLater(`mr-edit-${a.id}`);
    }, 'The proposed action could not be saved.');
  }

  /** "Confirm": saves the row as it is with the suggested people — the reviewer's confirmation. */
  confirmSuggestion(a: MeetingReviewAction): void {
    const body: MeetingReviewActionUpdate = { ...toActionUpdate(draftOf(a, this.poolOptions())), assigneeIds: [...a.suggestedAssigneeIds] };
    this.write(a.id, this.meetings.updateAction(this.projectId(), this.meetingId(), a.id, body), saved => {
      const row = saved.actions.find(x => x.id === a.id);
      if (row) this.toggleTick(row, row.startsTicked);
      this.say(`${rowName(a)}: ${this.suggestionNames(a)} assigned.`);
      this.focusLater(`mr-edit-${a.id}`);
    }, 'The assignees could not be saved.');
  }

  skip(a: MeetingReviewAction): void {
    this.write(a.id, this.meetings.skip(this.projectId(), this.meetingId(), a.id), saved => {
      this.say(saved.status === 'completed' ? `${rowName(a)} skipped. The review is finished.` : `${rowName(a)} skipped.`);
      this.focusLater(saved.status === 'completed' ? 'mr-heading' : `mr-restore-${a.id}`);
    }, 'The proposed action could not be skipped.');
  }

  restore(a: MeetingReviewAction): void {
    this.write(a.id, this.meetings.unskip(this.projectId(), this.meetingId(), a.id), () => {
      this.say(`${rowName(a)} restored.`);
      this.focusLater(`mr-skip-${a.id}`);
    }, 'The proposed action could not be restored.');
  }

  private write(id: string, call: ReturnType<ProjectMeetingService['skip']>, done: (r: MeetingReview) => void, fallback: string): void {
    if (this.busyRow()) return;
    this.busyRow.set(id);
    this.clearRowError(id);
    call.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.busyRow.set(null);
        if (!res.data) return;
        this.setReview(res.data);
        done(res.data);
      },
      error: err => {
        this.busyRow.set(null);
        this.setRowError(id, showErrorHere(err) ?? fallback);
        this.focusLater(`mr-row-error-${id}`);
      },
    });
  }

  private setRowError(id: string, text: string): void { this.rowErrors.update(m => new Map(m).set(id, text)); }
  private clearRowError(id: string): void {
    if (this.rowErrors().has(id)) this.rowErrors.update(m => { const n = new Map(m); n.delete(id); return n; });
  }

  // ── Meeting fields ────────────────────────────────────────────────────────────────────────────

  editMeeting(): void {
    const r = this.review();
    if (!r) return;
    this.meetingDraft.set({ title: r.title, meetingNumber: r.meetingNumber ?? '', meetingDate: r.meetingDate ?? '' });
    this.meetingError.set(null);
    this.focusLater('mr-m-title');
  }

  patchMeeting(patch: Partial<MeetingDraft>): void { this.meetingDraft.update(d => d ? { ...d, ...patch } : d); }

  cancelMeeting(): void {
    this.meetingDraft.set(null);
    this.meetingError.set(null);
    this.focusLater('mr-edit-meeting');
  }

  saveMeeting(): void {
    const d = this.meetingDraft();
    if (!d || this.meetingSaving()) return;
    this.meetingSaving.set(true);
    this.meetingError.set(null);
    this.meetings.updateMeeting(this.projectId(), this.meetingId(), {
      title: d.title,
      meetingNumber: d.meetingNumber.trim() ? d.meetingNumber : null,
      meetingDate: d.meetingDate || null,
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.meetingSaving.set(false);
        if (res.data) this.setReview(res.data);
        this.meetingDraft.set(null);
        this.say('Meeting details saved.');
        this.focusLater('mr-edit-meeting');
      },
      error: err => {
        this.meetingSaving.set(false);
        this.meetingError.set(showErrorHere(err) ?? 'The meeting details could not be saved.');
        this.focusLater('mr-meeting-error');
      },
    });
  }

  // ── Convert ───────────────────────────────────────────────────────────────────────────────────

  askCreate(): void {
    const rows = this.toCreate();
    if (!rows.length || this.createBlockedReason() || this.converting()) return;
    this.confirmIds = rows.map(a => a.id);
    this.confirmCount.set(rows.length);
    this.convertError.set(null);
    this.convertDialog()?.open();
  }

  onCreateAnswer(yes: boolean): void {
    const ids = this.confirmIds;
    this.confirmIds = [];
    if (!yes) { this.focusLater('mr-create'); return; }
    if (!ids.length) return;
    this.converting.set(true);
    this.meetings.convert(this.projectId(), this.meetingId(), ids).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.converting.set(false);
        const out = res.data;
        if (!out) return;
        this.results.set(new Map(out.results.map(r => [r.actionId, r])));
        this.setReview(out.review);
        const created = out.results.filter(r => r.outcome === 'created').length;
        const refused = out.results.length - created;
        this.say(refused
          ? `${created} action item${created === 1 ? '' : 's'} created, ${refused} refused. The reasons are shown on the rows.`
          : `${created} action item${created === 1 ? '' : 's'} created.`);
        const firstRefused = out.results.find(r => r.outcome === 'refused');
        this.focusLater(firstRefused ? `mr-reason-${firstRefused.actionId}` : 'mr-summary');
      },
      error: err => {
        this.converting.set(false);
        this.convertError.set(showErrorHere(err)
          ?? (err?.status === 403 ? 'You do not have permission to create action items.' : 'The action items could not be created.'));
        this.focusLater('mr-convert-error');
      },
    });
  }

  // ── Finish / re-open ──────────────────────────────────────────────────────────────────────────

  askFinish(): void {
    if (this.finishing()) return;
    this.finishError.set(null);
    this.finishDialog()?.open();
  }

  onFinishAnswer(yes: boolean): void {
    if (!yes) { this.focusLater('mr-finish'); return; }
    this.runFinish(this.meetings.complete(this.projectId(), this.meetingId()), 'The review is finished.', 'mr-reopen',
      'The review could not be finished.');
  }

  reopen(): void {
    this.runFinish(this.meetings.reopen(this.projectId(), this.meetingId()), 'The review is open again.', 'mr-finish',
      'The review could not be re-opened.');
  }

  private runFinish(call: ReturnType<ProjectMeetingService['complete']>, said: string, focus: string, fallback: string): void {
    if (this.finishing()) return;
    this.finishing.set(true);
    call.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: res => {
        this.finishing.set(false);
        if (res.data) this.setReview(res.data);
        this.drafts.set(new Map());
        this.say(said);
        this.focusLater(focus);
      },
      error: err => {
        this.finishing.set(false);
        this.finishError.set(showErrorHere(err) ?? fallback);
        this.focusLater('mr-finish-error');
      },
    });
  }

  // ── File ──────────────────────────────────────────────────────────────────────────────────────

  readonly fileError = signal<string | null>(null);

  download(): void {
    const d = this.detail();
    if (!d?.documentId) return;
    this.fileError.set(null);
    this.documents.download(d.documentId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: blob => {
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = d.fileName || 'minutes';
        a.click();
        URL.revokeObjectURL(url);
      },
      error: err => this.fileError.set(showErrorHere(err) ?? 'The minutes file could not be downloaded.'),
    });
  }

  // ── Leaving ───────────────────────────────────────────────────────────────────────────────────

  private hasUnsaved(): boolean { return this.dirtyRowIds().length > 0 || this.meetingDirty(); }

  /**
   * The route's `unsavedChangesGuard`: unsaved row or meeting changes ask first (the shared confirm
   * dialog). Stay answers at once; Leave only once the dialog has closed (`hidden.bs.modal`) — leaving
   * earlier destroys the page, and with it the dialog, while Bootstrap is still fading it out. Closed
   * without an answer (Escape — the dialog gives focus back itself) = stay.
   */
  canLeave(): boolean | Promise<boolean> {
    if (!this.hasUnsaved()) return true;
    const dialog = this.leaveDialog();
    if (!dialog) return true;
    this.leaveAnswer?.(false);
    const opener = document.activeElement as HTMLElement | null;
    return new Promise<boolean>(resolve => {
      let leaving = false;
      const answer = (leave: boolean) => {
        if (this.leaveAnswer !== answer) return;
        this.leaveAnswer = undefined;
        if (leave) { leaving = true; return; }
        resolve(false);
        afterNextRender(() => opener?.focus(), { injector: this.injector });
      };
      this.leaveAnswer = answer;
      dialog.open();
      dialog.modalEl?.nativeElement.addEventListener('hidden.bs.modal', () => {
        if (leaving) { resolve(true); return; }
        if (this.leaveAnswer === answer) { this.leaveAnswer = undefined; resolve(false); }
      }, { once: true });
    });
  }

  onLeaveAnswer(leave: boolean): void {
    this.leaveAnswer?.(leave);
  }

  onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.hasUnsaved()) event.preventDefault();
  }

  // ── Small things ──────────────────────────────────────────────────────────────────────────────

  private say(text: string): void {
    // A repeated sentence is still read: clear first, then set on the next frame.
    this.announcement.set('');
    afterNextRender(() => this.announcement.set(text), { injector: this.injector });
  }

  private focusLater(id: string): void {
    afterNextRender(() => document.getElementById(id)?.focus(), { injector: this.injector });
  }
}
