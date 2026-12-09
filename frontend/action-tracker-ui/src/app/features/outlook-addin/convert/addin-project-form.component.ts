import { DOCUMENT } from '@angular/common';
import {
  Component, DestroyRef, ElementRef, Injector, OnInit, afterNextRender, computed, effect, inject, input, output, signal,
  untracked, viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Subscription } from 'rxjs';
import { showErrorHere } from '../../../core/http/server-reason';
import { PersonOption, ProjectPeopleValue } from '../../../models/project-people.model';
import { injectWorkspaceCalendar } from '../../../services/workspace-calendar.service';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { OwnerOrgUnitSelectComponent } from '../../../shared/components/owner-org-unit-select/owner-org-unit-select.component';
import { ProjectClassificationSelectComponent } from '../../../shared/components/project-classification-select/project-classification-select.component';
import { ProjectPeopleFieldsComponent } from '../../../shared/components/project-people-fields/project-people-fields.component';
import { WorkingDayHintComponent } from '../../../shared/components/working-day-hint/working-day-hint.component';
import { WorkingDaysComponent } from '../../../shared/components/working-days/working-days.component';
import { ownerOrgUnitCreate } from '../../../shared/utils/owner-org-unit.util';
import { emptyPeopleValue, peoplePatch, userListOptions } from '../../../shared/utils/project-people.util';
import { nonWorkingDatesMessage, workingDayValidator } from '../../../shared/validators/working-day.validator';
import { ProjectPriority, ProjectType, StrategicObjectiveOption } from '../../projects/models/project.models';
import { ProjectService } from '../../projects/services/project.service';
import { WorkspaceService } from '../../workspaces/services/workspace.service';
import { EmailLinkRecord, EmailProjectResult, WorkspaceTarget } from '../models/outlook-addin.models';
import { OutlookEmail } from '../models/outlook-mail.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { AddinSessionService } from '../services/addin-session.service';
import { OutlookAddinApiService } from '../services/outlook-addin-api.service';
import { AddinConvertRunner, ConvertResultView, outcomeMessage, recoveredResult } from './addin-convert-runner';
import { AddinFileListComponent } from './addin-file-list.component';
import {
  DESCRIPTION_LIMIT, PROJECT_FILES_SENTENCE, TITLE_MAX_LENGTH, cleanSubject, duplicateMessage, duplicateOf, emailPayload,
  preferredWorkspace, rememberWorkspace, rememberedWorkspace, requiredText,
} from './convert-email';

const PRIORITIES: { value: ProjectPriority; label: string }[] = [
  { value: ProjectPriority.Low, label: 'Low' },
  { value: ProjectPriority.Medium, label: 'Medium' },
  { value: ProjectPriority.High, label: 'High' },
  { value: ProjectPriority.Critical, label: 'Critical' },
];

/**
 * WO-2026-13 O-5, form 3: **Create project** — a workspace from `targets/workspaces?for=project` (the last one used
 * remembered per user); name = the subject without "RE:" / "FW:"; description = the body text; classification (global)
 * — Strategic only where the workspace can take one, then its objective is required — and internal classification;
 * owning org unit; lead PM from the workspace's Project Managers list (the user when on it); the people fields
 * (sponsors required); planned dates with the working-day hint; priority. The project is created as **Draft** and
 * submitted from KUmmand Center. The e-mail's files are listed with AM-3's sentence: a project keeps none.
 *
 * The web app's components and validators do the field work; the server decides and its reason is shown on the form.
 */
@Component({
  selector: 'app-addin-project-form',
  standalone: true,
  imports: [
    ReactiveFormsModule, ProjectClassificationSelectComponent, OwnerOrgUnitSelectComponent, ProjectPeopleFieldsComponent,
    WorkingDayHintComponent, WorkingDaysComponent, ConfirmDialogComponent, AddinFileListComponent,
  ],
  providers: [AddinConvertRunner],
  templateUrl: './addin-project-form.component.html',
})
export class AddinProjectFormComponent implements OnInit {
  readonly email = input.required<OutlookEmail>();
  readonly created = output<ConvertResultView>();

  private readonly api = inject(OutlookAddinApiService);
  private readonly workspaces = inject(WorkspaceService);
  private readonly projects = inject(ProjectService);
  protected readonly session = inject(AddinSessionService);
  private readonly forms = inject(AddinFormState);
  protected readonly runner = inject(AddinConvertRunner);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly storage = inject(DOCUMENT).defaultView?.localStorage ?? null;
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly dupDialog = viewChild.required<ConfirmDialogComponent>('dupDialog');

  protected readonly priorities = PRIORITIES;
  protected readonly ProjectType = ProjectType;
  protected readonly descriptionLimit = DESCRIPTION_LIMIT;
  protected readonly titleMax = TITLE_MAX_LENGTH;
  protected readonly filesSentence = PROJECT_FILES_SENTENCE;

  protected readonly form = inject(FormBuilder).nonNullable.group({
    workspaceId: [''],
    name: ['', [requiredText, Validators.maxLength(TITLE_MAX_LENGTH)]],
    description: [''],
    projectType: [ProjectType.Operational as ProjectType],
    strategicObjectiveId: [''],
    internalClassificationId: [null as string | null],
    ownerOrgUnitId: [null as string | null],
    projectManagerUserId: ['', Validators.required],
    priority: [ProjectPriority.Medium as ProjectPriority],
    plannedStartDate: ['', Validators.required],
    plannedEndDate: ['', Validators.required],
  });

  protected readonly targets = signal<WorkspaceTarget[] | null>(null);
  protected readonly targetsError = signal<string | null>(null);
  protected readonly workspaceId = signal<string | null>(null);
  protected readonly target = computed(() => this.targets()?.find(t => t.workspaceId === this.workspaceId()) ?? null);
  protected readonly canBeStrategic = computed(() => this.target()?.canCreateStrategicProject === true);
  protected readonly calendar = injectWorkspaceCalendar(() => this.workspaceId());

  /** The workspace's Project Managers list; null while loading. */
  protected readonly pmOptions = signal<PersonOption[] | null>(null);
  protected readonly pmNote = signal<string | null>(null);
  protected readonly objectives = signal<StrategicObjectiveOption[] | null>(null);
  protected readonly objectivesError = signal<string | null>(null);
  protected readonly people = signal<ProjectPeopleValue>(emptyPeopleValue());
  private pmSub: Subscription | null = null;
  private objectivesSub: Subscription | null = null;

  protected readonly tried = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly dupMessage = signal('');
  private pendingBefore: EmailLinkRecord[] | null = null;
  private readonly formValue = signal(this.form.getRawValue());
  protected readonly isStrategic = computed(() => this.formValue().projectType === ProjectType.Strategic);
  protected readonly descriptionLength = computed(() => this.formValue().description.length);
  protected readonly nameLength = computed(() => this.formValue().name.length);
  protected readonly leadPm = computed(() => this.formValue().projectManagerUserId || null);
  protected readonly limits = computed(() => this.session.context()?.documents ?? null);

  private baseline = '';
  private applying = false;

  constructor() {
    this.form.controls.plannedStartDate.addValidators(
      workingDayValidator(() => this.calendar(), () => null, 'Planned start date'));
    this.form.controls.plannedEndDate.addValidators(
      workingDayValidator(() => this.calendar(), () => null, 'Planned end date'));

    effect(() => {
      this.calendar();
      untracked(() => {
        this.form.controls.plannedStartDate.updateValueAndValidity({ emitEvent: false });
        this.form.controls.plannedEndDate.updateValueAndValidity({ emitEvent: false });
      });
    });
    effect(() => {
      this.people();
      untracked(() => this.check());
    });

    this.form.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      this.formValue.set(this.form.getRawValue());
      this.check();
    });
    this.form.controls.workspaceId.valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(id => this.workspaceChanged(id || null));
    this.form.controls.projectType.valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(type => this.typeChanged(type));
    this.destroyRef.onDestroy(() => { this.pmSub?.unsubscribe(); this.objectivesSub?.unsubscribe(); });
  }

  ngOnInit(): void {
    const email = this.email();
    this.form.patchValue({ name: cleanSubject(email), description: email.bodyText ?? '' }, { emitEvent: false });
    this.formValue.set(this.form.getRawValue());
    this.baseline = this.snapshot();
    this.loadWorkspaces();
  }

  private loadWorkspaces(): void {
    this.targetsError.set(null);
    this.api.workspaceTargets('project').pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: list => {
        this.targets.set(list);
        const userId = this.session.context()?.user.userId ?? '';
        const preferred = preferredWorkspace(list, rememberedWorkspace(this.storage, userId, 'project'));
        if (preferred && !this.form.controls.workspaceId.value) {
          this.applyDefault(() => this.form.controls.workspaceId.setValue(preferred));
        }
      },
      error: err => {
        this.targets.set([]);
        this.targetsError.set(showErrorHere(err) ?? 'The workspaces could not be loaded.');
      },
    });
  }

  protected retryWorkspaces(): void {
    this.targets.set(null);
    this.loadWorkspaces();
  }

  /**
   * Another workspace: its PM list (the user preselected when on it), its classifications, its objectives; the lead
   * PM, the classification, the objective and the additional PMs are cleared (they belong to one workspace). Sponsors,
   * viewers and team members are any active user and stay.
   */
  private workspaceChanged(workspaceId: string | null): void {
    this.workspaceId.set(workspaceId);
    this.form.patchValue({ projectManagerUserId: '', internalClassificationId: null, strategicObjectiveId: '' }, { emitEvent: false });
    if (!this.canBeStrategic() && this.form.controls.projectType.value === ProjectType.Strategic) {
      this.form.controls.projectType.setValue(ProjectType.Operational, { emitEvent: false });
    }
    this.formValue.set(this.form.getRawValue());
    this.people.update(p => ({ ...p, additionalManagers: [] }));
    this.loadPms(workspaceId);
    this.objectives.set(null);
    if (this.isStrategic()) this.loadObjectives();
  }

  private loadPms(workspaceId: string | null): void {
    this.pmSub?.unsubscribe();
    this.pmOptions.set(null);
    this.pmNote.set(null);
    if (!workspaceId) return;
    const me = this.session.context()?.user;
    const onList = this.target()?.isOnProjectManagersList === true;
    this.pmSub = this.workspaces.getProjectManagers(workspaceId).subscribe({
      next: res => {
        const list = userListOptions(res.data);
        this.pmOptions.set(list);
        const mine = me && list.find(p => p.userId.toLowerCase() === me.userId.toLowerCase());
        if (mine) this.applyDefault(() => this.form.controls.projectManagerUserId.setValue(mine.userId));
      },
      error: err => {
        showErrorHere(err);
        // The list cannot be read here (a workspace seen only through its PM list): the user, when on it, is the choice.
        const self = onList && me ? [{ userId: me.userId, fullName: me.name, email: me.email }] : [];
        this.pmOptions.set(self);
        this.pmNote.set(self.length
          ? "The workspace's Project Managers list could not be loaded; you are on it, so you can be the lead."
          : "The workspace's Project Managers list could not be loaded.");
        if (self.length) this.applyDefault(() => this.form.controls.projectManagerUserId.setValue(self[0].userId));
      },
    });
  }

  private typeChanged(type: ProjectType): void {
    const objective = this.form.controls.strategicObjectiveId;
    if (type === ProjectType.Strategic) {
      objective.setValidators(Validators.required);
      this.loadObjectives();
    } else {
      objective.clearValidators();
      objective.setValue('', { emitEvent: false });
      this.objectives.set(null);
    }
    objective.updateValueAndValidity({ emitEvent: false });
  }

  private loadObjectives(): void {
    const workspaceId = this.workspaceId();
    this.objectivesSub?.unsubscribe();
    this.objectivesError.set(null);
    if (!workspaceId) return;
    this.objectives.set(null);
    this.objectivesSub = this.projects.getStrategicObjectivesForWorkspace(workspaceId).subscribe({
      next: res => this.objectives.set(res.data ?? []),
      error: err => {
        this.objectives.set([]);
        this.objectivesError.set(showErrorHere(err) ?? "The workspace's strategic objectives could not be loaded.");
      },
    });
  }

  // ── Create ────────────────────────────────────────────────────────────────────────────────────────────────────────

  protected async create(): Promise<void> {
    if (this.runner.busy()) return;
    this.tried.set(true);
    this.error.set(null);
    this.form.markAllAsTouched();
    const problem = this.firstProblem();
    if (problem) {
      if (problem.message) this.error.set(problem.message);
      afterNextRender(() => this.focus(problem.focus), { injector: this.injector });
      return;
    }

    this.runner.start('Checking what was already made from this e-mail…');
    const before = await this.runner.records(this.email());
    const duplicate = before ? duplicateOf(before, 'Project') : null;
    if (duplicate) {
      this.runner.stop();
      this.pendingBefore = before;
      this.dupMessage.set(duplicateMessage(duplicate));
      this.dupDialog().open();
      return;
    }
    await this.send(before);
  }

  protected onDuplicate(confirmed: boolean): void {
    if (confirmed) {
      this.runner.start('Creating…');
      void this.send(this.pendingBefore);
    } else {
      afterNextRender(() => this.focus('addin-create'), { injector: this.injector });
    }
  }

  private async send(before: EmailLinkRecord[] | null): Promise<void> {
    const email = this.email();
    const v = this.form.getRawValue();
    const strategic = v.projectType === ProjectType.Strategic;
    const request = this.api.convertProject({
      name: v.name.trim(),
      ...(v.description.trim() ? { description: v.description } : {}),
      workspaceId: v.workspaceId,
      projectType: v.projectType,
      ...(v.internalClassificationId ? { internalClassificationId: v.internalClassificationId } : {}),
      ...ownerOrgUnitCreate(v.ownerOrgUnitId),
      ...(strategic && v.strategicObjectiveId ? { strategicObjectiveId: v.strategicObjectiveId } : {}),
      priority: v.priority,
      projectManagerUserId: v.projectManagerUserId,
      ...peoplePatch(null, this.people()),
      plannedStartDate: v.plannedStartDate,
      plannedEndDate: v.plannedEndDate,
      email: emailPayload(email),
    });

    const base = this.session.context()?.webAppBaseUrl ?? '';
    const outcome = await this.runner.send('Project', request, email, before,
      (r: EmailProjectResult) => projectResult(r, base), recoveredResult);
    this.runner.stop();
    if (outcome.kind === 'created') {
      rememberWorkspace(this.storage, this.session.context()?.user.userId ?? '', 'project', v.workspaceId);
      this.forms.setDirty(false);
      this.created.emit(outcome.view);
      return;
    }
    this.error.set(outcomeMessage(outcome, 'Project'));
    afterNextRender(() => this.focus('addin-create-error'), { injector: this.injector });
  }

  private firstProblem(): { focus: string; message?: string } | null {
    const c = this.form.controls;
    if (!c.workspaceId.value) return { focus: 'addin-pr-workspace' };
    if (c.name.invalid) return { focus: 'addin-convert-first' };
    if (this.isStrategic() && !c.strategicObjectiveId.value) return { focus: 'addin-pr-objective' };
    if (!c.projectManagerUserId.value) return { focus: 'addin-pr-lead' };
    if (c.plannedStartDate.hasError('required')) return { focus: 'addin-pr-start' };
    if (c.plannedEndDate.hasError('required')) return { focus: 'addin-pr-end' };
    const dates = nonWorkingDatesMessage(this.calendar(), [
      { field: 'Planned start date', value: c.plannedStartDate.value },
      { field: 'Planned end date', value: c.plannedEndDate.value },
    ]);
    if (dates) return { focus: c.plannedStartDate.hasError('nonWorkingDay') ? 'addin-pr-start' : 'addin-pr-end', message: dates };
    if (!this.people().sponsors.length) return { focus: 'addin-pr-sponsors' };
    return null;
  }

  /** A field's own message: required (or too long), once touched or after Create. A non-working day has its own hint. */
  protected invalid(name: 'name' | 'plannedStartDate' | 'plannedEndDate' | 'projectManagerUserId' | 'strategicObjectiveId'): boolean {
    const control = this.form.controls[name];
    const own = control.hasError('required') || control.hasError('maxlength');
    return own && (control.touched || this.tried());
  }

  protected setPeople(value: ProjectPeopleValue): void {
    this.people.set(value);
  }

  private snapshot(): string {
    const p = this.people();
    const ids = (list: PersonOption[]) => list.map(x => x.userId);
    return JSON.stringify([
      this.form.getRawValue(), ids(p.additionalManagers), ids(p.sponsors), ids(p.viewers), ids(p.teamMembers),
    ]);
  }

  private applyDefault(apply: () => void): void {
    const wasDirty = this.forms.dirty();
    this.applying = true;
    try { apply(); } finally { this.applying = false; }
    if (!wasDirty) this.baseline = this.snapshot();
    this.check();
  }

  private check(): void {
    if (this.applying) return;
    this.forms.setDirty(this.snapshot() !== this.baseline);
  }

  private focus(id: string): void {
    this.host.nativeElement.querySelector<HTMLElement>(`#${id}`)?.focus();
  }
}

function projectResult(r: EmailProjectResult, base: string): ConvertResultView {
  return {
    type: 'Project',
    code: r.project.projectCode,
    title: r.project.name,
    url: `${base}/projects/${r.project.id}`,
    statusLabel: r.project.statusLabel,
    files: r.files.map(f => ({ name: f.fileName, size: f.size, attached: f.status === 'attached', reason: f.reason ?? null })),
    descriptionCut: r.descriptionCut,
    emailTextCut: r.emailTextCut,
    recovered: false,
  };
}
