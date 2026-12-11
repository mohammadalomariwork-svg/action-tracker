/**
 * WO-2026-11 P-3: which view the project page opens with — the Gantt chart (default)
 * or the List (the milestone grid). A `?view=` in the URL wins (deep link); otherwise
 * the last view the user chose in this browser (localStorage); otherwise the Gantt.
 * Only a choice made on the switch is remembered, not a deep link.
 * WO-2026-11 P-5: a third view, Risks (the project's risk register).
 * WO-2026-12 F-2: a fourth, Status updates (`?view=updates` — the notifications link there).
 * WO-2026-12 F-3: a fifth, Decisions (`?view=decisions` — the decision notifications link there).
 * 2026-12-08: Details (the project's fields and approval history) and People (the People panel)
 * after List — they used to sit above the switch, which now has only the stats cards above it.
 * WO-2026-14 MM-4: Meetings, last (`?view=meetings` — the import notification links there); the
 * page offers it only while AI document parsing is on or the project has meetings.
 */
export type ProjectView = 'gantt' | 'list' | 'details' | 'people' | 'risks' | 'updates' | 'decisions' | 'meetings';

/** In the order of the switch's buttons. */
export const PROJECT_VIEWS: readonly ProjectView[] = ['gantt', 'list', 'details', 'people', 'risks', 'updates', 'decisions', 'meetings'];

export const DEFAULT_PROJECT_VIEW: ProjectView = 'gantt';
export const PROJECT_VIEW_STORAGE_KEY = 'ku-project-view';

/** The view a value names (case and surrounding spaces ignored), or null. */
export function parseProjectView(value: unknown): ProjectView | null {
  if (typeof value !== 'string') return null;
  const v = value.trim().toLowerCase();
  return (PROJECT_VIEWS as readonly string[]).includes(v) ? v as ProjectView : null;
}

/** `?view=` first, then the stored choice, then the Gantt. Unknown values are ignored. */
export function resolveProjectView(queryValue: string | null | undefined, storedValue: string | null | undefined): ProjectView {
  return parseProjectView(queryValue) ?? parseProjectView(storedValue) ?? DEFAULT_PROJECT_VIEW;
}

/** The stored choice; null when storage is unavailable (private mode, blocked). */
export function readStoredProjectView(storage: Pick<Storage, 'getItem'> | null = browserStorage()): string | null {
  try {
    return storage?.getItem(PROJECT_VIEW_STORAGE_KEY) ?? null;
  } catch {
    return null;
  }
}

/** Remembers a choice; silently does nothing when storage is unavailable. */
export function storeProjectView(view: ProjectView, storage: Pick<Storage, 'setItem'> | null = browserStorage()): void {
  try {
    storage?.setItem(PROJECT_VIEW_STORAGE_KEY, view);
  } catch {
    /* storage blocked or full: the choice simply is not remembered */
  }
}

function browserStorage(): Storage | null {
  try {
    return typeof localStorage === 'undefined' ? null : localStorage;
  } catch {
    return null;
  }
}
