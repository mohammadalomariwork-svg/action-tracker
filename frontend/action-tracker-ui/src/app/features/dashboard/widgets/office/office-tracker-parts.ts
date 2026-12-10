import {
  ActionItem, ActionItemFilter, ActionPriority, ActionSource, ActionStatus,
} from '../../../../core/models/action-item.model';
import {
  OfficeActionsTrackerData, OfficeStatsTile, OfficeTrackerColumn, OfficeTrackerItemFacts,
} from '../../../../models/office-tracker-widget.model';

// WO-2026-12 W-4: what the office action tracker widgets share — the tracker's filters as list filters, its columns,
// board and owner groups, and its Excel rows. Pure functions, so their specs need no component. Every list is the
// widget's /items (the action-item list with `createdByOfficeOf`); nothing here decides what an office action is.

/**
 * The AM-2 sentence the W-4 widgets' feet say: "created by a VP" is the role (or the office staff list) now — someone who
 * leaves it stops counting.
 */
export const OFFICE_CREATORS_NOTE =
  'Office actions are those created by someone who holds the VP role or is on the office staff list now, '
  + 'and is an admin or member of the office workspace; who leaves the role or the list stops counting.';

// ── office.actions-stats ─────────────────────────────────────────────────────

/** Each tile's label and icon (the `tiles` setting's option labels). */
export const STATS_TILES: Readonly<Record<OfficeStatsTile, readonly [string, string]>> = {
  open: ['Open', 'bi bi-inbox'],
  overdue: ['Overdue', 'bi bi-alarm'],
  dueThisWeek: ['Due this week', 'bi bi-calendar-week'],
  onTime: ['On-time closure', 'bi bi-check2-circle'],
  daysToClose: ['Average days to close', 'bi bi-stopwatch'],
  extensions: ['Extension requests', 'bi bi-calendar-plus'],
};

// ── office.actions-tracker: filters ──────────────────────────────────────────

/** What the tracker's four filters hold: `all`, or the value as a string (a select's value). */
export interface TrackerChoice {
  /** `all`, `open`, `overdue` (open and overdue, ActionItemRules), or an `ActionStatus` number. */
  status: string;
  /** `all` or an `ActionSource` number. */
  source: string;
  /** `all` or an `ActionPriority` number. */
  priority: string;
  /** `all` or an owner's user id. */
  owner: string;
}

export const ALL_CHOICES: TrackerChoice = { status: 'all', source: 'all', priority: 'all', owner: 'all' };

export interface ChoiceOption { value: string; label: string }

/** The statuses in the board's order — client copy of `OfficeTrackerRules.BoardStatuses`, change both together. */
export const BOARD_STATUSES: readonly { code: ActionStatus; label: string }[] = [
  { code: ActionStatus.ToDo, label: 'To Do' },
  { code: ActionStatus.InProgress, label: 'In Progress' },
  { code: ActionStatus.InReview, label: 'In Review' },
  { code: ActionStatus.Overdue, label: 'Overdue' },
  { code: ActionStatus.Done, label: 'Done' },
  { code: ActionStatus.Deferred, label: 'Deferred' },
  { code: ActionStatus.Cancelled, label: 'Cancelled' },
];

export const STATUS_OPTIONS: readonly ChoiceOption[] = [
  { value: 'all', label: 'All statuses' },
  { value: 'open', label: 'Open' },
  { value: 'overdue', label: 'Open and overdue' },
  ...BOARD_STATUSES.map(s => ({ value: String(s.code), label: `Status: ${s.label}` })),
];

/** The by-source widget's order (OfficeTrackerRules.SourceOrder). */
export const SOURCE_OPTIONS: readonly ChoiceOption[] = [
  { value: 'all', label: 'All sources' },
  { value: String(ActionSource.Meeting), label: 'Meeting' },
  { value: String(ActionSource.Email), label: 'E-mail' },
  { value: String(ActionSource.Manual), label: 'Manual' },
  { value: String(ActionSource.ProjectMilestone), label: 'Project milestone' },
];

export const PRIORITY_OPTIONS: readonly ChoiceOption[] = [
  { value: 'all', label: 'All priorities' },
  { value: String(ActionPriority.Critical), label: 'Critical' },
  { value: String(ActionPriority.High), label: 'High' },
  { value: String(ActionPriority.Medium), label: 'Medium' },
  { value: String(ActionPriority.Low), label: 'Low' },
];

/** Whether a select's value is one of its options (a value the list does not offer is taken as `all`). */
export function offered(options: readonly ChoiceOption[], value: string): boolean {
  return options.some(o => o.value === value);
}

/**
 * The list filters of a choice — the action-item list's own (F-5 `createdByOfficeOf`, `source`; `openOnly` /
 * `overdueOnly` / `status` / `priority` / `assigneeId`), so the list is exactly the server's rows for them.
 */
export function trackerFilter(office: string | null | undefined, c: TrackerChoice):
  Omit<ActionItemFilter, 'pageNumber' | 'pageSize' | 'sortBy' | 'sortDescending'> {
  const filter: Omit<ActionItemFilter, 'pageNumber' | 'pageSize' | 'sortBy' | 'sortDescending'> =
    office ? { createdByOfficeOf: office } : {};
  if (c.status === 'open') filter.openOnly = true;
  else if (c.status === 'overdue') filter.overdueOnly = true;
  else if (offered(STATUS_OPTIONS, c.status) && c.status !== 'all') filter.status = Number(c.status) as ActionStatus;
  if (c.source !== 'all' && offered(SOURCE_OPTIONS, c.source)) filter.source = Number(c.source) as ActionSource;
  if (c.priority !== 'all' && offered(PRIORITY_OPTIONS, c.priority)) filter.priority = Number(c.priority) as ActionPriority;
  if (c.owner !== 'all' && c.owner) filter.assigneeId = c.owner;
  return filter;
}

/** Whether any filter is set (the empty list then says "No office action matches the filters"). */
export function anyChoice(c: TrackerChoice): boolean {
  return c.status !== 'all' || c.source !== 'all' || c.priority !== 'all' || c.owner !== 'all';
}

// ── office.actions-tracker: rows ─────────────────────────────────────────────

/** The column headers (the catalogue's option labels). The action's title is always the first column. */
export const TRACKER_HEADERS: Readonly<Record<OfficeTrackerColumn, string>> = {
  id: 'ID',
  department: 'Department',
  owner: 'Owner',
  source: 'Source',
  priority: 'Priority',
  assigned: 'Assigned',
  due: 'Planned end',
  daysOverdue: 'Days overdue',
  status: 'Status',
  lastUpdate: 'Last update',
  project: 'Project',
};

export const NUMERIC_COLUMNS: ReadonlySet<OfficeTrackerColumn> = new Set<OfficeTrackerColumn>(['daysOverdue']);

/** The facts of the data by item id (department, days overdue, last update, extension request). */
export function factsById(d: OfficeActionsTrackerData | null | undefined): ReadonlyMap<string, OfficeTrackerItemFacts> {
  return new Map((d?.items ?? []).map(f => [f.id.toLowerCase(), f]));
}

export function factsOf(map: ReadonlyMap<string, OfficeTrackerItemFacts>, item: ActionItem): OfficeTrackerItemFacts | undefined {
  return map.get(item.id.toLowerCase());
}

/** "Unassigned", the one owner, or the first and "+N". */
export function ownerText(item: ActionItem): string {
  const names = item.assignees.map(a => a.fullName);
  if (names.length === 0) return 'Unassigned';
  return names.length === 1 ? names[0] : `${names[0]} +${names.length - 1}`;
}

/** Every owner's name ("Unassigned" without one) — the export's and a row's full text. */
export function ownersFull(item: ActionItem): string {
  return item.assignees.length ? item.assignees.map(a => a.fullName).join('; ') : 'Unassigned';
}

/** The day part of an ISO date ("2026-12-10"), else ''. */
export function day(iso: string | null | undefined): string {
  return iso ? iso.slice(0, 10) : '';
}

/** The board's columns: every status of the order with its items (in the list's order), empty ones too. */
export function boardColumns(items: readonly ActionItem[]): { code: ActionStatus; label: string; items: ActionItem[] }[] {
  return BOARD_STATUSES.map(s => ({ ...s, items: items.filter(i => i.statusCode === s.code) }));
}

export interface OwnerGroup {
  /** The owner's user id; null = the unassigned items. */
  userId: string | null;
  name: string;
  items: ActionItem[];
  open: number;
}

/**
 * The items by owner: a shared item is under each of its owners (said under the view); owners by name, the unassigned
 * items last.
 */
export function ownerGroups(items: readonly ActionItem[]): OwnerGroup[] {
  const groups = new Map<string, OwnerGroup>();
  const none: OwnerGroup = { userId: null, name: 'Unassigned', items: [], open: 0 };
  for (const item of items) {
    const targets = item.assignees.length
      ? item.assignees.map(a => {
          const key = a.userId.toLowerCase();
          let g = groups.get(key);
          if (!g) groups.set(key, g = { userId: a.userId, name: a.fullName, items: [], open: 0 });
          return g;
        })
      : [none];
    for (const g of targets) {
      g.items.push(item);
      if (item.isOpen) g.open++;
    }
  }
  const named = [...groups.values()].sort((a, b) =>
    a.name.localeCompare(b.name, undefined, { sensitivity: 'base' }) || (a.userId ?? '').localeCompare(b.userId ?? ''));
  return none.items.length ? [...named, none] : named;
}

// ── office.actions-tracker: the Excel export ─────────────────────────────────

type Cell = string | number;

/** A file name without the characters Windows refuses. */
function fileSafe(text: string): string {
  return text.replace(/[\\/:*?"<>|]+/g, '-').replace(/\s+/g, ' ').trim();
}

/**
 * The tracker's export: a header row and every row of the filters chosen (all pages) in the list's order — the action
 * first, then the columns shown, values as numbers and `yyyy-MM-dd` days. Texts stay text (aoa_to_sheet writes
 * strings as strings, never as formulas).
 */
export function trackerSheet(
  d: OfficeActionsTrackerData, items: readonly ActionItem[],
): { rows: Cell[][]; fileName: string } {
  const facts = factsById(d);
  const header: Cell[] = ['Action', ...d.columns.map(c => TRACKER_HEADERS[c] ?? c)];
  const body = items.map(item => {
    const f = factsOf(facts, item);
    const cells: Cell[] = [item.title];
    for (const c of d.columns) {
      switch (c) {
        case 'id':          cells.push(item.actionId); break;
        case 'department':  cells.push(f?.departmentName ?? ''); break;
        case 'owner':       cells.push(ownersFull(item)); break;
        case 'source':      cells.push(item.sourceLabel); break;
        case 'priority':    cells.push(item.priorityLabel); break;
        case 'assigned':    cells.push(day(item.createdAt)); break;
        case 'due':         cells.push(day(item.dueDate)); break;
        case 'daysOverdue': cells.push(f?.daysOverdue ?? ''); break;
        case 'status':      cells.push(item.statusLabel); break;
        case 'lastUpdate':  cells.push(day(f?.lastUpdateAt) || 'None'); break;
        case 'project':     cells.push(item.projectName ?? ''); break;
      }
    }
    return cells;
  });
  const office = d.officeTitle ? ` ${d.officeTitle}` : '';
  return { rows: [header, ...body], fileName: `${fileSafe(`Office actions${office} ${day(d.asOf)}`)}.xlsx` };
}
