import { ChangeDetectionStrategy, Component, input } from '@angular/core';

import {
  PortfolioMilestoneRef, PortfolioProjectRef, PortfolioWidgetFrame, RagName,
} from '../../../../models/portfolio-widget.model';
import { StaffMeasure } from '../../../../models/dashboard-widget.model';
import { ActionDrill, DrillRow, RowDrill } from '../../shared/drilldown.model';
import { portfolioMilestonesDrill, portfolioProjectDrillRow, portfolioProjectsDrill } from '../drill-rows';

// WO-2026-12 W-1: what the six portfolio overview widgets share — the not-ready sentence, the office-action lists and
// the project / milestone lists behind a figure. Every list is the figure's own rows (the server's flags), so a list
// always has exactly the figure's number of rows.

/** Whether the portfolio has figures (state Ready). Otherwise the widget shows `message` and nothing else. */
export function isReady(d: PortfolioWidgetFrame | null | undefined): boolean {
  return d?.state === 'Ready';
}

/** The sentence a Ready portfolio carries beside its figures ("no org unit"), else null. */
export function readyNote(d: PortfolioWidgetFrame | null | undefined): string | null {
  return isReady(d) && d?.message ? d.message : null;
}

/** The sentence shown instead of the figures, or beside them (`note`). Text only. */
@Component({
  selector: 'app-portfolio-message',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p class="pf-msg" [class.pf-msg--note]="note()" role="status">
      <i [class]="note() ? 'bi bi-info-circle' : 'bi bi-building'" aria-hidden="true"></i>
      <span>{{ text() }}</span>
    </p>
  `,
  styles: [`
    :host { display: block; }
    .pf-msg {
      display: flex; align-items: center; gap: 8px; margin: 0; padding: 1rem 1.1rem;
      border: 1px dashed var(--bdh); border-radius: var(--r-lg); color: var(--t2); font-size: 13.5px;
      .bi { color: var(--accent); }
    }
    .pf-msg--note { padding: 0.45rem 0.7rem; border-style: solid; border-color: var(--bd); font-size: 12.5px; }
  `],
})
export class PortfolioMessageComponent {
  readonly text = input.required<string>();
  /** A note beside the figures (smaller), not the sentence in their place. */
  readonly note = input(false);
}

type ActionFilter = ActionDrill['filter'];

/**
 * The office actions behind a figure (F-5 `createdByOfficeOf`): the widget's route lists them under its scope and the
 * page's context; `department` narrows the list to one department row (its tab's key).
 */
export function officeActionsDrill(
  d: PortfolioWidgetFrame, title: string, subtitle: string, filter: ActionFilter,
  department?: string | null, measure?: StaffMeasure,
): ActionDrill {
  return {
    kind: 'actions', scope: 'all', title, subtitle, groupByStatus: !measure,
    filter: { createdByOfficeOf: d.officeWorkspaceId ?? undefined, ...filter },
    ...(department ? { context: { departmentId: department } } : {}),
    ...(measure ? { measure } : {}),
  };
}

const RAG_ORDER: Record<RagName, number> = { Red: 0, Amber: 1, Green: 2 };

/** Red first, then Amber, then Green; then by code. */
export function worstFirst(projects: readonly PortfolioProjectRef[]): PortfolioProjectRef[] {
  return [...projects].sort((a, b) => (RAG_ORDER[a.rag] ?? 3) - (RAG_ORDER[b.rag] ?? 3) || a.code.localeCompare(b.code));
}

/** Projects behind a figure, worst first. */
export function projectsBehind(title: string, subtitle: string, projects: readonly PortfolioProjectRef[]): RowDrill {
  return portfolioProjectsDrill(title, subtitle, worstFirst(projects));
}

/** Milestones behind a figure: overdue first, then by planned due day. */
export function milestonesBehind(title: string, subtitle: string, milestones: readonly PortfolioMilestoneRef[]): RowDrill {
  const sorted = [...milestones].sort((a, b) =>
    Number(b.overdue) - Number(a.overdue) || a.plannedDueDate.localeCompare(b.plannedDueDate) || a.code.localeCompare(b.code));
  return portfolioMilestonesDrill(title, subtitle, sorted);
}

/** Projects with a count of their own (decisions, high risks), each row opening that view of the project. */
export function projectsWithCount(
  title: string, subtitle: string, projects: readonly PortfolioProjectRef[],
  count: (p: PortfolioProjectRef) => number, words: (n: number) => string, view: string,
): RowDrill {
  const rows: DrillRow[] = worstFirst(projects.filter(p => count(p) > 0))
    .map(p => ({ ...portfolioProjectDrillRow(p), meta: words(count(p)), metaTone: 'neutral', linkQuery: { view } }));
  return { kind: 'rows', title, subtitle, rows, emptyText: 'No project counts here.' };
}

/** "1 project" / "3 projects". */
export function plural(n: number, one: string, many = `${one}s`): string {
  return `${n} ${n === 1 ? one : many}`;
}
