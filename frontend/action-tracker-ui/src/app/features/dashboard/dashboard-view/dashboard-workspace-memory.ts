import { Injectable } from '@angular/core';

import { parseId } from '../../../shared/utils/dashboard-context.util';

/** The `sessionStorage` key: `{ user, choices: { [dashboardId]: workspaceId | '' } }`. */
export const DASHBOARD_WORKSPACE_MEMORY_KEY = 'ku-dashboard-ws';

interface Stored {
  user: string;
  choices: Record<string, string>;
}

/**
 * WO-2026-15 DB-1: the workspace chosen on each dashboard, remembered for the browser session (this tab, until it is
 * closed) and for one user — so a tab change or a link without `ws` brings the choice back. The address still wins:
 * this is read only when the address names no workspace. `''` = "All workspaces" was chosen. Nothing here grants or
 * reveals anything: a remembered workspace the dashboard no longer offers is dropped like any other (the page checks
 * it against the answer's `workspaces`).
 */
@Injectable({ providedIn: 'root' })
export class DashboardWorkspaceMemory {
  /** The choice on `dashboardId`: a workspace id, `''` for all, `undefined` when none is remembered. */
  get(userId: string | null | undefined, dashboardId: string): string | undefined {
    const stored = this.read(userId);
    const value = stored?.choices[dashboardId];
    if (value === '') return '';
    return value ? parseId(value, 'workspace').value ?? undefined : undefined;
  }

  set(userId: string | null | undefined, dashboardId: string, workspaceId: string): void {
    if (!userId) return;
    const stored = this.read(userId) ?? { user: userId, choices: {} };
    stored.choices[dashboardId] = workspaceId;
    this.write(stored);
  }

  forget(userId: string | null | undefined, dashboardId: string): void {
    const stored = this.read(userId);
    if (!stored || !(dashboardId in stored.choices)) return;
    delete stored.choices[dashboardId];
    this.write(stored);
  }

  /** What is stored for `userId`; another user's choices (or none, or garbage) read as nothing. */
  private read(userId: string | null | undefined): Stored | null {
    if (!userId) return null;
    try {
      const raw = sessionStorage.getItem(DASHBOARD_WORKSPACE_MEMORY_KEY);
      const stored = raw ? JSON.parse(raw) as Partial<Stored> : null;
      return stored?.user === userId && stored.choices && typeof stored.choices === 'object'
        ? { user: userId, choices: { ...stored.choices } }
        : null;
    } catch {
      return null;
    }
  }

  private write(stored: Stored): void {
    try {
      sessionStorage.setItem(DASHBOARD_WORKSPACE_MEMORY_KEY, JSON.stringify(stored));
    } catch {
      // Storage full or switched off: the address still carries the choice.
    }
  }
}
