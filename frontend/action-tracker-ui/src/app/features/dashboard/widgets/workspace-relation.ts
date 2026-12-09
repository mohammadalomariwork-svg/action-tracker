// WO-2026-15 DB-1: what a widget says about the dashboard's workspace filter. The relation itself is the server's
// (`WidgetCatalog.WorkspaceFilter`, sent on every widget of /dashboards/mine); this is only its wording.

import { WidgetWorkspaceFilter } from '../../../models/dashboard-widget.model';

/** The note a widget shows while the page has a workspace filter; null = it follows the filter (nothing to say). */
export function workspaceRelationNote(relation: WidgetWorkspaceFilter | null | undefined): string | null {
  switch (relation) {
    case 'none':   return 'Not filtered by workspace';
    case 'partly': return 'Only project figures are filtered by workspace';
    default:       return null;
  }
}
