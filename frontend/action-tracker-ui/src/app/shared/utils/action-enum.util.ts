import { ActionPriority, ActionStatus } from '../../core/models/action-item.model';

/**
 * Reads an action item's status / priority the way the API sends it.
 *
 * The API writes enums as camelCase strings (`JsonStringEnumConverter` in Program.cs):
 * an action item carries `status: "inProgress"` with the number in `statusCode`
 * (`priority: "high"` / `priorityCode` alike), and `/management`'s recent activity
 * sends the PascalCase name (`"InProgress"`). The `ActionItem` model still types
 * `status` / `priority` as the numeric enums, so code keyed by `ActionStatus` /
 * `ActionPriority` must go through these.
 *
 * The code wins when it is a known value; otherwise the value is read as a number,
 * a numeric string or a name in any casing / spacing ("toDo", "ToDo", "To Do").
 * Anything else gives null.
 */
export function toActionStatus(value: unknown, code?: unknown): ActionStatus | null {
  return read(STATUS, value, code);
}

/** As {@link toActionStatus}, for `priority` / `priorityCode`. */
export function toActionPriority(value: unknown, code?: unknown): ActionPriority | null {
  return read(PRIORITY, value, code);
}

interface EnumTable { names: Map<string, number>; values: Set<number>; }

function table(e: Record<string, string | number>): EnumTable {
  const names = new Map<string, number>();
  const values = new Set<number>();
  for (const [name, v] of Object.entries(e)) {
    if (typeof v !== 'number') continue;   // skip the reverse mapping of a numeric enum
    names.set(key(name), v);
    values.add(v);
  }
  return { names, values };
}

const key = (s: string) => s.replace(/[^a-z]/gi, '').toLowerCase();

const STATUS = table(ActionStatus as unknown as Record<string, string | number>);
const PRIORITY = table(ActionPriority as unknown as Record<string, string | number>);

function read<E extends number>(t: EnumTable, value: unknown, code: unknown): E | null {
  for (const v of [code, value]) {
    if (typeof v === 'number') {
      if (t.values.has(v)) return v as E;
      continue;
    }
    if (typeof v !== 'string') continue;
    const s = v.trim();
    if (s === '') continue;
    if (/^\d+$/.test(s)) {
      if (t.values.has(+s)) return +s as E;
      continue;
    }
    const hit = t.names.get(key(s));
    if (hit !== undefined) return hit as E;
  }
  return null;
}
