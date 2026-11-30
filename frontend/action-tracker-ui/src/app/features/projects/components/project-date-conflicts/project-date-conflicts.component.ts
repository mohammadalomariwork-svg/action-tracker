import {
  ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';

import { ProjectService } from '../../services/project.service';
import { ItemDateConflict, MilestoneDateConflict, ProjectDateConflicts } from '../../models/project.models';
import { showErrorHere } from '../../../../core/http/server-reason';

/**
 * WO-2026-11 P-4 (rule 6): warning banner on the project page listing the project's
 * existing records whose planned dates do not nest — milestones outside the project,
 * action items outside their milestone — and, for information, project items with no
 * milestone. Read-only (`GET /projects/:id/date-conflicts`): nothing is changed here.
 * Shown to everyone who sees the project; nothing when there is nothing to report.
 */
@Component({
  selector: 'app-project-date-conflicts',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink],
  templateUrl: './project-date-conflicts.component.html',
  styleUrl: './project-date-conflicts.component.scss',
})
export class ProjectDateConflictsComponent {
  readonly projectId = input.required<string>();
  /** Any change reloads the report (the page passes a counter bumped after saves). */
  readonly reloadToken = input<unknown>(null);

  private readonly projectSvc = inject(ProjectService);

  readonly data = signal<ProjectDateConflicts | null>(null);
  readonly expanded = signal(false);

  readonly visible = computed(() => {
    const d = this.data();
    return !!d && (d.conflictCount > 0 || d.itemsWithoutMilestone.length > 0);
  });

  readonly summary = computed(() => {
    const d = this.data();
    if (!d) return '';
    const parts: string[] = [];
    if (d.itemsOutsideMilestone.length)
      parts.push(`${count(d.itemsOutsideMilestone.length, 'action item')} outside ${d.itemsOutsideMilestone.length === 1 ? 'its' : 'their'} milestone`);
    if (d.milestonesOutsideProject.length)
      parts.push(`${count(d.milestonesOutsideProject.length, 'milestone')} outside the project's planned dates`);
    if (d.itemsWithoutMilestone.length)
      parts.push(`${count(d.itemsWithoutMilestone.length, 'action item')} without a milestone`);
    return parts.join(', ') + '.';
  });

  constructor() {
    effect(() => {
      const id = this.projectId();
      this.reloadToken();
      untracked(() => this.load(id));
    });
  }

  toggle(): void {
    this.expanded.update(v => !v);
  }

  milestoneSide(m: MilestoneDateConflict): string {
    if (m.startsBeforeProject && m.endsAfterProject) return 'starts before and ends after the project';
    return m.startsBeforeProject ? 'starts before the project' : 'ends after the project';
  }

  itemSide(i: ItemDateConflict): string {
    const sides: string[] = [];
    if (i.startBeforeMilestone) sides.push('starts before');
    if (i.startAfterMilestone) sides.push('starts after');
    if (i.endBeforeMilestone) sides.push('ends before');
    if (i.endAfterMilestone) sides.push('ends after');
    return `${sides.join(', ')} the milestone`;
  }

  private load(projectId: string): void {
    this.projectSvc.getDateConflicts(projectId).subscribe({
      next: r => this.data.set(r.data ?? null),
      // The banner is optional: on a failure it stays away (the page itself loaded).
      error: err => { showErrorHere(err); this.data.set(null); },
    });
  }
}

function count(n: number, noun: string): string {
  return n === 1 ? `1 ${noun}` : `${n} ${noun}s`;
}
