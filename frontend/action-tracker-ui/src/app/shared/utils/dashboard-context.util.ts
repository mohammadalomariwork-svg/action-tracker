// WO-2026-12 F-8: the dashboard context values as the address carries them (`?dept=&project=&type=&rag=&period=`).
// Client copy of the parsing in `DashboardContextRules` (DashboardRules.cs) — **change both together**. The server
// answers a value that is not one with 400 and the reason below; the page leaves such a value out of the address
// instead and says so, so a hand-edited or old address never ends in an error page.

/** The department value that means "Other" (DashboardContextRules.OtherDepartment). */
export const OTHER_DEPARTMENT = 'other';

/** The named periods, in the order the filter bar offers them (DashboardContextRules.NamedPeriods). */
export const NAMED_PERIODS = ['thisMonth', 'thisQuarter', 'thisYear'] as const;
export type NamedPeriod = typeof NAMED_PERIODS[number];

/** No period asked for = this quarter (F-6's R7). */
export const DEFAULT_PERIOD: NamedPeriod = 'thisQuarter';

/** A range of days may be at most this many years long (DashboardContextRules.MaxPeriodYears). */
export const MAX_PERIOD_YEARS = 3;

/** `Enum.GetNames<ProjectType>()` — in the order of their values. */
export const PROJECT_TYPES = ['Operational', 'Strategic'] as const;
/** PortfolioRules.RagOrder. */
export const RAGS = ['Red', 'Amber', 'Green'] as const;

export const CHOOSE_DEPARTMENT = 'Choose a department.';
export const CHOOSE_PROJECT = 'Choose a project.';

export const PERIOD_LABEL: Record<NamedPeriod, string> = {
  thisMonth: 'This month', thisQuarter: 'This quarter', thisYear: 'This year',
};

/** A value as the server takes it (null = none), or the reason it would refuse it. */
export type Parsed = { value: string | null; problem: null } | { value: null; problem: string };

const ok = (value: string | null): Parsed => ({ value, problem: null });
const refused = (problem: string): Parsed => ({ value: null, problem });
const blank = (raw: string | null | undefined): raw is null | undefined | '' => !raw || !raw.trim();

const DAY = /^(\d{4})-(\d{2})-(\d{2})$/;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** A day `yyyy-MM-dd` that exists (DateOnly.TryParseExact), as [year, month, day]; null otherwise. */
export function parseDay(text: string): [number, number, number] | null {
  const m = DAY.exec(text);
  if (!m) return null;
  const [y, mo, d] = [+m[1], +m[2], +m[3]];
  if (y < 1 || mo < 1 || mo > 12 || d < 1 || d > daysInMonth(y, mo)) return null;
  return [y, mo, d];
}

const MONTH_DAYS = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];

function daysInMonth(year: number, month: number): number {
  return month === 2 && isLeap(year) ? 29 : MONTH_DAYS[month - 1];
}

function isLeap(year: number): boolean {
  return (year % 4 === 0 && year % 100 !== 0) || year % 400 === 0;
}

const dayKey = ([y, m, d]: readonly number[]) => y * 10000 + m * 100 + d;

/** `DateOnly.AddYears`: 29 February becomes 28 February in a year without one. */
function addYears([y, m, d]: readonly number[], years: number): [number, number, number] {
  const year = y + years;
  return [year, m, m === 2 && d === 29 && !isLeap(year) ? 28 : d];
}

const two = (n: number) => String(n).padStart(2, '0');
const dayText = ([y, m, d]: readonly number[]) => `${String(y).padStart(4, '0')}-${two(m)}-${two(d)}`;

/** The named period a value names (any case, trimmed), or null. */
function namedPeriodOf(raw: string): NamedPeriod | null {
  const value = raw.trim().toLowerCase();
  return NAMED_PERIODS.find(p => p.toLowerCase() === value) ?? null;
}

/**
 * The period as the address and the API carry it — a named period as written here, a range as `yyyy-MM-dd..yyyy-MM-dd`
 * — or the server's reason for refusing it (DashboardContextRules.Period / PeriodValue). Blank = none (this quarter).
 */
export function parsePeriod(raw: string | null | undefined): Parsed {
  if (blank(raw)) return ok(null);
  const named = namedPeriodOf(raw);
  if (named) return ok(named);
  const parts = raw.trim().split('..');
  const from = parts.length === 2 ? parseDay(parts[0]) : null;
  const to = parts.length === 2 ? parseDay(parts[1]) : null;
  if (!from || !to)
    return refused(`"${raw}" is not a period. Use ${NAMED_PERIODS.join(', ')} or a range of days yyyy-MM-dd..yyyy-MM-dd.`);
  return rangeProblem(from, to) ?? ok(`${dayText(from)}..${dayText(to)}`);
}

function rangeProblem(from: readonly number[], to: readonly number[]): Parsed | null {
  if (dayKey(to) < dayKey(from)) return refused('A period cannot end before it starts.');
  if (dayKey(to) >= dayKey(addYears(from, MAX_PERIOD_YEARS))) return refused(`A period can be at most ${MAX_PERIOD_YEARS} years long.`);
  return null;
}

/** The custom range of the filter bar (two date inputs, `yyyy-MM-dd`): the period value, or why it is not one. */
export function rangePeriod(from: string, to: string): Parsed {
  if (!from || !to) return refused('Choose the first and the last day of the period.');
  const a = parseDay(from);
  const b = parseDay(to);
  if (!a || !b) return refused('Enter both days as dates.');
  return rangeProblem(a, b) ?? ok(`${dayText(a)}..${dayText(b)}`);
}

/** The two days of a range value; null for a named period or none. */
export function periodRange(value: string | null | undefined): { from: string; to: string } | null {
  if (blank(value) || namedPeriodOf(value)) return null;
  const [from, to] = value.trim().split('..');
  return parseDay(from ?? '') && parseDay(to ?? '') ? { from, to } : null;
}

/** The department a value names (DashboardContextRules.Department): `other` (any case) or a unit id, lower case. */
export function parseDepartment(raw: string | null | undefined): Parsed {
  if (blank(raw)) return ok(null);
  const value = raw.trim();
  if (value.toLowerCase() === OTHER_DEPARTMENT) return ok(OTHER_DEPARTMENT);
  if (GUID.test(value)) return ok(value.toLowerCase());
  return refused(`"${raw}" is not a department. Use a department's id or "${OTHER_DEPARTMENT}".`);
}

/** The project type a value names (any case), as the API writes it (DashboardContextRules.ProjectTypeOf). */
export function parseProjectType(raw: string | null | undefined): Parsed {
  if (blank(raw)) return ok(null);
  const name = PROJECT_TYPES.find(t => t.toLowerCase() === raw.trim().toLowerCase());
  return name ? ok(name) : refused(`"${raw}" is not a project type. Use ${PROJECT_TYPES.join(' or ')}.`);
}

/** The RAG a value names (any case), as the API writes it (DashboardContextRules.RagOf). */
export function parseRag(raw: string | null | undefined): Parsed {
  if (blank(raw)) return ok(null);
  const name = RAGS.find(r => r.toLowerCase() === raw.trim().toLowerCase());
  return name ? ok(name) : refused(`"${raw}" is not a RAG. Use ${RAGS.join(', ')}.`);
}

/**
 * A record id of the address (`ws`, `project`, `root`), lower case. The API binds these as Guid and answers 400
 * without a sentence of ours for anything else, so the page leaves such a value out with this one.
 */
export function parseId(raw: string | null | undefined, what: string): Parsed {
  if (blank(raw)) return ok(null);
  return GUID.test(raw.trim()) ? ok(raw.trim().toLowerCase()) : refused(`"${raw}" is not a ${what}.`);
}

/** The year of the address: one of `years`, else left out. */
export function parseYear(raw: string | null | undefined, years: readonly number[]): Parsed {
  if (blank(raw)) return ok(null);
  const year = Number(raw.trim());
  return Number.isInteger(year) && years.includes(year) ? ok(String(year)) : refused(`"${raw}" is not a year this dashboard offers.`);
}

/** "This quarter", or the range's days as words ("1 Jan 2026 – 31 Mar 2026"). */
export function periodLabel(value: string | null | undefined, from?: string, to?: string): string {
  const named = blank(value) ? DEFAULT_PERIOD : namedPeriodOf(value);
  if (named) return PERIOD_LABEL[named];
  const range = periodRange(value);
  return range ? `${dayWords(range.from)} – ${dayWords(range.to)}` : `${dayWords(from ?? '')} – ${dayWords(to ?? '')}`;
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** `yyyy-MM-dd` as "1 Jan 2026" (no time zone involved). */
export function dayWords(text: string): string {
  const day = parseDay(text);
  return day ? `${day[2]} ${MONTHS[day[1] - 1]} ${day[0]}` : text;
}
