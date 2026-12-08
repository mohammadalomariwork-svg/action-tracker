import {
  ChangeDetectionStrategy, Component, Injector, afterNextRender, computed, effect, inject, input, signal, untracked,
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { WorkspaceHealthThresholds } from '../../../../../models/workspace-office.model';
import { WorkspaceOfficeService } from '../../../../../services/workspace-office.service';
import { HasPermissionDirective } from '../../../../../shared';
import {
  HEALTH_THRESHOLD_MAX, HEALTH_THRESHOLD_MIN, healthThresholdProblem, parseThreshold, workingDays,
} from '../../../../../shared/utils/health-thresholds.util';
import { showErrorHere } from '../../../../../core/http/server-reason';

type Mode = 'defaults' | 'own';

/**
 * Workspace Settings → "Project health thresholds" (WO-2026-12 F-6, AM-3): how many working days a project's
 * planned end may slip past its baseline end before the portfolio dashboards colour it amber or red. Everyone who
 * opens the page sees the pair in use and where it comes from; this workspace's admins and the Admin role
 * (`canManage`) with `Workspaces.Edit` choose the system defaults or a pair of their own. The pair is checked here
 * as the server checks it (`healthThresholdProblem`); the server's reason for a refused save is shown in the section.
 */
@Component({
  selector: 'app-health-thresholds-section',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [HasPermissionDirective],
  templateUrl: './health-thresholds-section.component.html',
  styleUrl: './health-thresholds-section.component.scss',
})
export class HealthThresholdsSectionComponent {
  private readonly service = inject(WorkspaceOfficeService);
  private readonly injector = inject(Injector);

  readonly workspaceId = input.required<string>();
  /** This workspace's admins or an Admin (`canManageSettings`); `Workspaces.Edit` on top. */
  readonly canManage = input(false);

  readonly min = HEALTH_THRESHOLD_MIN;
  readonly max = HEALTH_THRESHOLD_MAX;
  readonly workingDays = workingDays;

  readonly stored = signal<WorkspaceHealthThresholds | null>(null);
  readonly loading = signal(true);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);

  readonly mode = signal<Mode>('defaults');
  readonly amberText = signal('');
  readonly redText = signal('');
  /** Shown after Save was pressed (and for the server's refusal). */
  readonly problem = signal<string | null>(null);
  readonly announcement = signal('');

  /** What a save would send: both null for the defaults. */
  readonly requested = computed(() => this.mode() === 'defaults'
    ? { amberFromWorkingDays: null, redAboveWorkingDays: null }
    : { amberFromWorkingDays: parseThreshold(this.amberText()), redAboveWorkingDays: parseThreshold(this.redText()) });

  /** True when the form says what is stored (Save stays disabled). */
  readonly unchanged = computed(() => {
    const s = this.stored();
    if (!s) return true;
    const r = this.requested();
    return s.usesSystemDefaults
      ? this.mode() === 'defaults'
      : this.mode() === 'own' && r.amberFromWorkingDays === (s.amberFromWorkingDays ?? null)
        && r.redAboveWorkingDays === (s.redAboveWorkingDays ?? null);
  });

  private readonly loadOnWorkspace = effect(() => {
    const id = this.workspaceId();
    untracked(() => this.load(id));
  });

  private load(workspaceId: string): void {
    this.loading.set(true);
    this.loadError.set(null);
    this.service.getHealthThresholds(workspaceId).subscribe({
      next: res => {
        this.apply(res.data ?? null);
        this.loading.set(false);
      },
      error: (err: HttpErrorResponse) => {
        this.loadError.set(showErrorHere(err) ?? 'The project health thresholds could not be loaded.');
        this.loading.set(false);
      },
    });
  }

  /** The form shows what is stored; with the defaults in use, "own" starts from the defaults. */
  private apply(t: WorkspaceHealthThresholds | null): void {
    this.stored.set(t);
    if (!t) return;
    this.mode.set(t.usesSystemDefaults ? 'defaults' : 'own');
    this.amberText.set(String(t.amberFromWorkingDays ?? t.systemAmberFromWorkingDays));
    this.redText.set(String(t.redAboveWorkingDays ?? t.systemRedAboveWorkingDays));
    this.problem.set(null);
  }

  setMode(mode: Mode): void {
    this.mode.set(mode);
    this.problem.set(null);
  }

  onAmber(text: string): void {
    this.amberText.set(text);
    this.problem.set(null);
  }

  onRed(text: string): void {
    this.redText.set(text);
    this.problem.set(null);
  }

  reset(): void {
    this.apply(this.stored());
    this.focus('htModeDefaults', 'htModeOwn');
  }

  save(event?: Event): void {
    event?.preventDefault();
    if (this.busy() || this.unchanged()) return;
    const body = this.requested();
    const problem = healthThresholdProblem(body.amberFromWorkingDays, body.redAboveWorkingDays);
    if (problem) {
      this.problem.set(problem);
      this.focus('htAmber');
      return;
    }
    this.busy.set(true);
    this.problem.set(null);
    this.service.setHealthThresholds(this.workspaceId(), body).subscribe({
      next: res => {
        this.busy.set(false);
        this.apply(res.data ?? null);
        const t = res.data;
        this.announce(t?.usesSystemDefaults
          ? 'Saved. This workspace uses the system defaults.'
          : `Saved. Amber from ${workingDays(t?.effectiveAmberFromWorkingDays ?? 0)}, red above ${workingDays(t?.effectiveRedAboveWorkingDays ?? 0)}.`);
      },
      error: (err: HttpErrorResponse) => {
        this.busy.set(false);
        this.problem.set(showErrorHere(err) ?? 'The thresholds could not be saved.');
        this.focus('htProblem');
      },
    });
  }

  private announce(text: string): void {
    this.announcement.set('');
    afterNextRender(() => this.announcement.set(text), { injector: this.injector });
  }

  private focus(id: string, fallbackId?: string): void {
    afterNextRender(() => {
      const target = document.getElementById(id) as HTMLElement | null;
      const usable = target && !(target as HTMLInputElement).disabled ? target : null;
      (usable ?? (fallbackId ? document.getElementById(fallbackId) : null))?.focus();
    }, { injector: this.injector });
  }
}
