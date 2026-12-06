import { CanDeactivateFn } from '@angular/router';

/** A page that may hold unsaved work (WO-2026-11 D-4: the dashboard builder). */
export interface LeaveGuarded {
  /** True = leave; false or a promise resolving to false = stay. The page asks the user itself. */
  canLeave(): boolean | Promise<boolean>;
}

/** Asks the page before leaving it — the builder warns about unsaved changes. */
export const unsavedChangesGuard: CanDeactivateFn<LeaveGuarded> = component => component?.canLeave?.() ?? true;
