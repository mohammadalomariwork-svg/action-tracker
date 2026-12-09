/**
 * Shapes of the project Gantt (WO-2026-11 P-3). Geometry and working-day arithmetic live in
 * `gantt-layout.util.ts` (pure, unit-tested).
 */
import { ActionItem } from '../../../../core/models/action-item.model';
import { MilestoneResponse } from '../../models/milestone.models';
import { MilestoneFormInitial } from '../milestone-form/milestone-form.component';
import { ItemFormInitial } from './gantt-item-form/gantt-item-form.component';
import { PlannedSpan } from './gantt-layout.util';

/** What the hover tooltip shows for one bar. */
export interface GanttTooltip {
  type: 'project' | 'milestone' | 'action';
  title: string;
  status: string;
  startDate: string | null;
  endDate: string | null;
  progress?: number;
  /** WO-2026-15 PC-1 (the project bar only): Completion — the planned window passed in working days. */
  completion?: number;
  /** WO-2026-15 PC-1 (the project bar only): Actions done — the project stats' completion rate. */
  actionsDone?: number;
  priority?: string;
  assignees?: string[];
  actualStartDate?: string | null;
  actualEndDate?: string | null;
  varianceDays?: number | null;
  subItemCount?: number;
  subItemDoneCount?: number;
  baselineStart?: string | null;
  baselineEnd?: string | null;
  addedAfterBaseline?: boolean;
  /** WO-2026-12 F-1: "Gate", "Key milestone" or "Gate · Key milestone" (milestones only). */
  marks?: string;
  x: number;
  y: number;
}

export type GanttTooltipExtra = Partial<Omit<GanttTooltip, 'type' | 'title' | 'status' | 'startDate' | 'endDate' | 'x' | 'y'>>;

/** A bar's identity: `p:<id>` the project, `m:<id>` a milestone, `i:<id>` an item, `new-m` / `new-i` an unsaved one. */
export type BarKey = string;

/** What the details panel edits. */
export interface GanttPanelTarget {
  kind: 'milestone' | 'item';
  /** The milestone or item being edited; absent for a new one. */
  milestone?: MilestoneResponse;
  item?: ActionItem;
  milestoneInitial?: Partial<MilestoneFormInitial>;
  itemInitial?: ItemFormInitial;
  /** Item 7: tick "move its action items" (the bar was moved). */
  moveItemsInitially?: boolean;
  /** Items that would move with the milestone (0 = no option). */
  movableItemCount?: number;
  /** Opened by a drop or a drag: it holds unsaved values from the start. */
  fromDrag: boolean;
  /** The bar it belongs to (focus returns there). */
  barKey: BarKey;
}

/** A bar being dragged. */
export interface GanttDrag {
  key: BarKey;
  mode: 'move' | 'start' | 'end';
  origin: PlannedSpan;
  pointerId: number;
  startX: number;
  startY: number;
  trackWidth: number;
  pointerType: string;
  /** The drag has begun (moved past the threshold, or held on touch). */
  active: boolean;
  /** The span the pointer proposes now. */
  span: PlannedSpan;
  workingDays: number;
}

/** Where a palette chip would land. */
export interface GanttDropTarget {
  kind: 'milestone' | 'item';
  /** For an item: the milestone row it is over; null = no milestone (General). */
  milestoneId: string | null;
  span: { start: string; end: string } | null;
  text: string;
}
