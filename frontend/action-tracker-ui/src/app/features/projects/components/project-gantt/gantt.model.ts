/**
 * Shapes of the project Gantt (WO-2026-11 P-3). The geometry itself lives in
 * `gantt-layout.util.ts` (pure, unit-tested).
 */

/** The visible time span of the chart, in milliseconds since the epoch. */
export interface GanttRange {
  start: Date;
  end: Date;
  totalMs: number;
}

/** A dated record that may widen the range: either end may be missing. */
export interface GanttSpan {
  start: string | null | undefined;
  end: string | null | undefined;
}

/** A bar's position as percentages of the range (left edge, width). */
export interface GanttBarGeometry {
  left: number;
  width: number;
}

/** One month band of the header, as percentages of the range. */
export interface GanttMonthTick {
  label: string;
  left: number;
  width: number;
}

/** What the hover tooltip shows for one bar. */
export interface GanttTooltip {
  type: 'project' | 'milestone' | 'action';
  title: string;
  status: string;
  startDate: string | null;
  endDate: string | null;
  progress?: number;
  priority?: string;
  assignees?: string[];
  /** Action items only (WO-2026-11 A-1). */
  actualStartDate?: string | null;
  actualEndDate?: string | null;
  varianceDays?: number | null;
  /** Action items only (WO-2026-11 A-2): sub-items, shown as "x of y done". */
  subItemCount?: number;
  subItemDoneCount?: number;
  x: number;
  y: number;
}

/** Extra tooltip lines a bar may pass. */
export type GanttTooltipExtra = Partial<Pick<GanttTooltip,
  'progress' | 'priority' | 'assignees' | 'actualStartDate' | 'actualEndDate' | 'varianceDays' | 'subItemCount' | 'subItemDoneCount'>>;
