/**
 * WO-2026-16 SW-2b — a workspace's own routes answer only people who have it in their workspace list
 * (the Admin and PMO roles, its admins and members, a division's admins and members for its sub-workspaces);
 * everyone else gets 404. The API says it on the record: `inWorkspaceList: false` on a project or an action item,
 * left out for everyone who has the workspace in their list. `canOpenWorkspace: false` / `viaProjectRole: true`
 * (WO-2026-11 P-2: a private workspace reached only through a project role) are outside the list too.
 */
export interface WorkspaceListFlags {
  inWorkspaceList?: boolean | null;
  canOpenWorkspace?: boolean;
  viaProjectRole?: boolean;
}

/** The record's workspace can be opened: links to it, and its own routes, are for these callers only. */
export function isInWorkspaceList(record: WorkspaceListFlags | null | undefined): boolean {
  return record?.inWorkspaceList !== false && record?.canOpenWorkspace !== false && record?.viaProjectRole !== true;
}

/**
 * Whether a project edit form may read the workspace's internal classifications and strategic objectives:
 * the workspace is in the caller's list, or the caller is on its Project Managers list (`pmOptions`, read through
 * the project; null = not loaded, so not yet). Anyone else would get 404 — the fields keep the project's values.
 */
export function canReadWorkspaceFormLists(
  record: WorkspaceListFlags | null | undefined,
  pmOptions: readonly { userId: string }[] | null | undefined,
  myUserId: string | null | undefined,
): boolean {
  if (isInWorkspaceList(record)) return true;
  if (record?.canOpenWorkspace === false || !myUserId) return false;
  return (pmOptions ?? []).some(p => p.userId.toLowerCase() === myUserId.toLowerCase());
}
