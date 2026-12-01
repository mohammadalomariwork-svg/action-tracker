import {
  ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';

import { ProjectService } from '../../services/project.service';
import { ProjectScheduleChange, ProjectScheduleChanges } from '../../models/project.models';
import { showErrorHere } from '../../../../core/http/server-reason';
import { recordTypeLabel, scheduleCauseLabel, shiftLabel } from '../../../../shared/utils/schedule-baseline.util';

/**
 * WO-2026-11 P-4b (AM-6, rule 6): "Schedule changes" on the project page — every change of a
 * planned date after the project's baseline (the project's own, its milestones', its action
 * items'), newest first, with who, when, old → new dates and the reason. Visible to everyone
 * who can see the project (`GET /projects/:id/schedule-changes`). Read-only.
 */
@Component({
  selector: 'app-project-schedule-changes',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink],
  templateUrl: './project-schedule-changes.component.html',
  styleUrl: './project-schedule-changes.component.scss',
})
export class ProjectScheduleChangesComponent {
  readonly projectId = input.required<string>();
  /** Any change reloads the list (the page bumps it after saves). */
  readonly reloadToken = input<unknown>(null);

  private readonly projectSvc = inject(ProjectService);

  readonly data = signal<ProjectScheduleChanges | null>(null);
  readonly error = signal<string | null>(null);
  readonly expanded = signal(false);

  /** The first rows shown before "Show all". */
  readonly limit = 10;
  readonly shown = computed(() => {
    const all = this.data()?.changes ?? [];
    return this.expanded() ? all : all.slice(0, this.limit);
  });

  readonly recordTypeLabel = recordTypeLabel;
  readonly causeLabel = scheduleCauseLabel;
  readonly shiftLabel = shiftLabel;

  constructor() {
    effect(() => {
      const id = this.projectId();
      this.reloadToken();
      untracked(() => this.load(id));
    });
  }

  link(c: ProjectScheduleChange): unknown[] | null {
    if (!c.recordAvailable) return null;
    switch (c.recordType) {
      case 'milestone':  return ['/projects', this.projectId(), 'milestones', c.recordId];
      case 'actionItem': return ['/actions', c.recordId, 'view'];
      default:           return null;
    }
  }

  toggle(): void {
    this.expanded.update(v => !v);
  }

  private load(projectId: string): void {
    this.error.set(null);
    this.projectSvc.getScheduleChanges(projectId).subscribe({
      next: r => this.data.set(r.data ?? null),
      error: err => {
        this.data.set(null);
        this.error.set(showErrorHere(err) ?? 'The schedule changes could not be loaded.');
      },
    });
  }
}
