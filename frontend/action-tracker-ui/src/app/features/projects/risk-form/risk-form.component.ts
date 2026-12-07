import {
  Component,
  ElementRef,
  Injector,
  Input,
  OnInit,
  afterNextRender,
  inject,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { ReactiveFormsModule, FormBuilder, FormControl, FormGroup, Validators } from '@angular/forms';

import { ProjectRiskService } from '../../../services/project-risk.service';
import { WorkspaceService } from '../../workspaces/services/workspace.service';
import { ProjectPeopleService } from '../../../services/project-people.service';
import { ToastService } from '../../../core/services/toast.service';
import { ProjectRisk, RiskKind, RISK_CATEGORIES, RISK_KINDS, RISK_STATUSES } from '../../../models/project-risk.model';
import { AssignableUser } from '../../../core/models/action-item.model';
import { RiskRatingBadgeComponent } from '../../../shared/components/risk-rating-badge/risk-rating-badge.component';
import { showErrorHere } from '../../../core/http/server-reason';
import {
  closedDateToKeep, firstAcceptedNewRiskDueDate, newRiskDueDateProblem,
} from '../../../shared/utils/risk-form.util';


const PROB_LABELS: Record<number, string> = {
  1: 'Rare', 2: 'Unlikely', 3: 'Possible', 4: 'Likely', 5: 'Almost Certain',
};
const IMPACT_LABELS: Record<number, string> = {
  1: 'Negligible', 2: 'Minor', 3: 'Moderate', 4: 'Major', 5: 'Severe',
};

interface RiskForm {
  kind:            FormControl<RiskKind>;   // WO-2026-12 F-1
  title:           FormControl<string>;
  description:     FormControl<string>;
  category:        FormControl<string>;
  probabilityScore: FormControl<number>;
  impactScore:     FormControl<number>;
  status:          FormControl<string>;
  riskOwnerUserId: FormControl<string>;
  dueDate:         FormControl<string>;
  mitigationPlan:  FormControl<string>;
  contingencyPlan: FormControl<string>;
  notes:           FormControl<string>;
}

@Component({
  selector: 'app-risk-form',
  standalone: true,
  imports: [CommonModule, ReactiveFormsModule, RiskRatingBadgeComponent],
  templateUrl: './risk-form.component.html',
  styleUrl: './risk-form.component.scss',
})
export class RiskFormComponent implements OnInit {
  @Input({ required: true }) projectId!: string;
  @Input({ required: true }) workspaceId!: string;
  @Input() risk: ProjectRisk | null = null;
  /**
   * WO-2026-11 P-2: the caller sees the workspace only through a project role —
   * owners come from the project's people (`GET /projects/:id/assignable-users`)
   * instead of the workspace's list, which answers 404 to them.
   */
  @Input() viaProjectRole = false;

  saved = output<ProjectRisk>();
  cancelled = output<void>();

  private readonly fb           = inject(FormBuilder);
  private readonly riskService  = inject(ProjectRiskService);
  private readonly workspaceSvc = inject(WorkspaceService);
  private readonly peopleSvc    = inject(ProjectPeopleService);
  private readonly toast        = inject(ToastService);
  private readonly injector     = inject(Injector);

  /** WO-2026-11 P-5: a refused save shows the server's reason here (no toast). */
  readonly saveError = signal<string | null>(null);
  private readonly saveErrorEl = viewChild<ElementRef<HTMLElement>>('saveErrorEl');
  /** WO-2026-11 P-5: the first due date the server accepts for a new risk (null on edit — no rule). */
  readonly dueDateMin = signal<string | null>(null);

  readonly categories  = RISK_CATEGORIES;
  readonly statuses    = RISK_STATUSES;
  readonly kinds       = RISK_KINDS;   // WO-2026-12 F-1
  readonly probLabels  = PROB_LABELS;
  readonly impactLabels = IMPACT_LABELS;
  readonly scores      = [1, 2, 3, 4, 5];

  saving = signal(false);
  users  = signal<AssignableUser[]>([]);

  form: FormGroup<RiskForm> = this.fb.group({
    kind:            this.fb.nonNullable.control<RiskKind>('Risk'),
    title:           this.fb.nonNullable.control('', [Validators.required, Validators.maxLength(300)]),
    description:     this.fb.nonNullable.control('', [Validators.required, Validators.maxLength(2000)]),
    category:        this.fb.nonNullable.control('', Validators.required),
    probabilityScore: this.fb.nonNullable.control(3, [Validators.required, Validators.min(1), Validators.max(5)]),
    impactScore:     this.fb.nonNullable.control(3, [Validators.required, Validators.min(1), Validators.max(5)]),
    status:          this.fb.nonNullable.control('Open', Validators.required),
    riskOwnerUserId: this.fb.nonNullable.control(''),
    dueDate:         this.fb.nonNullable.control(''),
    mitigationPlan:  this.fb.nonNullable.control('', Validators.maxLength(2000)),
    contingencyPlan: this.fb.nonNullable.control('', Validators.maxLength(2000)),
    notes:           this.fb.nonNullable.control('', Validators.maxLength(2000)),
  });

  get isEdit(): boolean {
    return this.risk !== null;
  }

  get computedScore(): number {
    return this.form.controls.probabilityScore.value * this.form.controls.impactScore.value;
  }

  get computedRating(): string {
    const s = this.computedScore;
    if (s >= 20) return 'Critical';
    if (s >= 12) return 'High';
    if (s >= 5) return 'Medium';
    return 'Low';
  }

  ngOnInit(): void {
    // WO-2026-11 P-5: the create validator refuses a due date that is not in the future
    // (server's UTC clock); an edit has no such rule.
    if (!this.risk) {
      this.dueDateMin.set(firstAcceptedNewRiskDueDate());
      this.form.controls.dueDate.addValidators(
        c => newRiskDueDateProblem(c.value) ? { pastDueDate: true } : null);
      this.form.controls.dueDate.updateValueAndValidity({ emitEvent: false });
    }

    if (this.viaProjectRole && this.projectId) {
      this.peopleSvc.assignableUsers(this.projectId).subscribe({
        next: res => { if (res.success) this.users.set(res.data); },
      });
    } else if (this.workspaceId) {
      this.workspaceSvc.getAssignableUsers(this.workspaceId).subscribe({
        next: res => { if (res.success) this.users.set(res.data); },
      });
    }

    if (this.risk) {
      this.form.patchValue({
        kind:            this.risk.kind === 'Issue' ? 'Issue' : 'Risk',   // F-1: rows from before F-1 are Risks
        title:           this.risk.title,
        description:     this.risk.description,
        category:        this.risk.category,
        probabilityScore: this.risk.probabilityScore,
        impactScore:     this.risk.impactScore,
        status:          this.risk.status,
        riskOwnerUserId: this.risk.riskOwnerUserId ?? '',
        dueDate:         this.risk.dueDate ? this.risk.dueDate.substring(0, 10) : '',
        mitigationPlan:  this.risk.mitigationPlan ?? '',
        contingencyPlan: this.risk.contingencyPlan ?? '',
        notes:           this.risk.notes ?? '',
      });
    }
  }

  /** The due-date problem to show under the field (create only), once the field was used. */
  get dueDateProblem(): string | null {
    const c = this.form.controls.dueDate;
    return !this.isEdit && (c.touched || c.dirty) ? newRiskDueDateProblem(c.value) : null;
  }

  submit(): void {
    // The clock may have passed midnight UTC since the form opened.
    if (!this.isEdit) {
      this.dueDateMin.set(firstAcceptedNewRiskDueDate());
      this.form.controls.dueDate.updateValueAndValidity({ emitEvent: false });
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.saveError.set(null);
    const v = this.form.getRawValue();

    if (this.isEdit) {
      this.riskService.updateRisk(this.projectId, this.risk!.id, {
        title:           v.title,
        description:     v.description,
        category:        v.category,
        probabilityScore: v.probabilityScore,
        impactScore:     v.impactScore,
        status:          v.status,
        kind:            v.kind,   // WO-2026-12 F-1
        riskOwnerUserId: v.riskOwnerUserId || undefined,
        dueDate:         v.dueDate || undefined,
        // WO-2026-11 P-5: the server copies this field; without it a risk that stays Closed lost its closed date.
        closedDate:      closedDateToKeep(this.risk, v.status),
        mitigationPlan:  v.mitigationPlan || undefined,
        contingencyPlan: v.contingencyPlan || undefined,
        notes:           v.notes || undefined,
      }).subscribe({
        next: res => {
          this.saving.set(false);
          if (res.success) {
            this.toast.success('Risk updated successfully.');
            this.saved.emit(res.data);
          }
        },
        error: err => this.showSaveError(err, 'Failed to update risk.'),
      });
    } else {
      this.riskService.createRisk(this.projectId, {
        projectId:       this.projectId,
        title:           v.title,
        description:     v.description,
        category:        v.category,
        probabilityScore: v.probabilityScore,
        impactScore:     v.impactScore,
        status:          v.status !== 'Open' ? v.status : undefined,
        kind:            v.kind,   // WO-2026-12 F-1
        riskOwnerUserId: v.riskOwnerUserId || undefined,
        dueDate:         v.dueDate || undefined,
        mitigationPlan:  v.mitigationPlan || undefined,
        contingencyPlan: v.contingencyPlan || undefined,
        notes:           v.notes || undefined,
      }).subscribe({
        next: res => {
          this.saving.set(false);
          if (res.success) {
            this.toast.success('Risk created successfully.');
            this.saved.emit(res.data);
          }
        },
        error: err => this.showSaveError(err, 'Failed to create risk.'),
      });
    }
  }

  /** WO-2026-11 P-5: the server's reason in the form (focus on it), instead of two toasts. */
  private showSaveError(err: unknown, fallback: string): void {
    this.saving.set(false);
    this.saveError.set(showErrorHere(err) ?? fallback);
    afterNextRender(() => this.saveErrorEl()?.nativeElement.focus(), { injector: this.injector });
  }

  close(): void {
    this.cancelled.emit();
  }
}
