import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

import { environment } from '../../../../../environments/environment';
import { ApiResponse } from '../../../../core/models/api-response.model';
import { ProjectDecision } from '../../../../models/project-decision.model';
import {
  ProjectMilestoneWidgetRow, ProjectWidgetFrame, ProjectWidgetProject,
} from '../../../../models/project-widget.model';
import { ActionDrill, DrillRow, RowDrill } from '../../shared/drilldown.model';
import { portfolioMilestoneDrillRow } from '../drill-rows';
import { isReady } from '../portfolio/portfolio-parts';

// WO-2026-12 W-3: what the seven project drill-down widgets share — which project they show, the sentence shown in its
// place, and the lists behind a figure. Every list is the figure's own rows (the server's), so a list has exactly the
// figure's number of rows; an action list goes through the widget's route with the project (the server's `/items`).

/** The office is Ready and the context's project is one of the viewer's: the figures can be drawn. */
export function projectShown(d: ProjectWidgetFrame | null | undefined): d is ProjectWidgetFrame & { project: ProjectWidgetProject } {
  return isReady(d) && d?.projectState === 'Shown' && !!d.project;
}

/**
 * The sentence shown instead of the figures: the office's (no office chosen …), else the project's ("Choose a project.",
 * "This project is not available to you." — never a name: a hidden project is answered like a made-up one).
 */
export function projectSentence(d: ProjectWidgetFrame | null | undefined): string {
  if (!isReady(d)) return d?.message ?? 'There is nothing to show here.';
  return d?.projectMessage ?? 'Choose a project.';
}

/** "PRJ-2026-071 · ERP upgrade" — a panel's subtitle while a project is shown. */
export function projectSubtitle(d: ProjectWidgetFrame | null | undefined): string {
  return projectShown(d) ? `${d.project.code} · ${d.project.name}` : '';
}

/** The project's action items behind a figure, grouped by status, through the widget's route (its scope and context). */
export function projectActionsDrill(
  p: ProjectWidgetProject, title: string, subtitle: string, filter: ActionDrill['filter'] = {},
): ActionDrill {
  return { kind: 'actions', scope: 'all', title, subtitle, groupByStatus: true, filter: { projectId: p.id, ...filter } };
}

/** A milestone of the shown project as W-1's milestone row (gate / key mark, forecast, planned day; its page). */
export function projectMilestoneDrillRow(m: ProjectMilestoneWidgetRow, p: ProjectWidgetProject): DrillRow {
  return portfolioMilestoneDrillRow({
    id: m.id, code: m.code, name: m.name, projectId: p.id, projectCode: p.code, projectName: p.name,
    departmentKey: p.departmentKey, departmentName: p.departmentName, plannedDueDate: m.plannedDueDate,
    baselineDueDate: m.baselineDueDate, forecast: m.forecast, forecastLabel: m.forecastLabel,
    varianceWorkingDays: m.varianceWorkingDays, isGate: m.isGate, isKeyMilestone: m.isKeyMilestone,
    dueInPeriod: false, onTimeInPeriod: false, next30: false, overdue: m.forecast === 'Overdue',
  });
}

/** Milestones of the shown project as a drawer level, in the server's order. */
export function projectMilestonesDrill(
  title: string, subtitle: string, rows: readonly ProjectMilestoneWidgetRow[], p: ProjectWidgetProject,
): RowDrill {
  return {
    kind: 'rows', title, subtitle, rows: rows.map(m => projectMilestoneDrillRow(m, p)),
    emptyText: 'No milestone counts here.',
    headerLink: { label: 'Open the project plan', link: ['/projects', p.id] },
  };
}

/** "Behind by 12 working days" — a variance in working days, signed by the server (+ later, − earlier). */
export function workingDaysWords(days: number | null | undefined, later = 'late', earlier = 'early'): string | null {
  if (days == null) return null;
  if (days === 0) return 'on baseline';
  const n = Math.abs(days);
  return `${n} working day${n === 1 ? '' : 's'} ${days > 0 ? later : earlier}`;
}

/** "Today" / "1 day ago" / "7 days ago". */
export function daysAgo(days: number | null | undefined): string | null {
  if (days == null) return null;
  return days <= 0 ? 'today' : days === 1 ? '1 day ago' : `${days} days ago`;
}

/** The two requests the project widgets make themselves: none reads data a widget did not already get from the server. */
@Injectable({ providedIn: 'root' })
export class ProjectWidgetActions {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiBaseUrl}/projects`;

  /** One decision as the Decide dialog shows it (`GET /projects/{id}/decisions/{decisionId}`, Projects.View). */
  decision(projectId: string, decisionId: string): Observable<ApiResponse<ProjectDecision>> {
    return this.http.get<ApiResponse<ProjectDecision>>(`${this.apiUrl}/${projectId}/decisions/${decisionId}`);
  }
}
