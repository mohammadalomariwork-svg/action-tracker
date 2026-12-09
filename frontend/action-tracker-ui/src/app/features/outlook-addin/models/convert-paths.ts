import { ConvertKind, OutlookAddinContext } from './outlook-addin.models';

/** One of the three things the pane can make from an e-mail, with its words. */
export interface ConvertPath {
  kind: ConvertKind;
  /** The home screen's button and the form's heading. */
  label: string;
  /** The form's first field. */
  titleLabel: string;
}

const PATHS: ConvertPath[] = [
  { kind: 'action-item', label: 'Create action item', titleLabel: 'Title' },
  { kind: 'project-item', label: 'Add action item to a project', titleLabel: 'Title' },
  { kind: 'project', label: 'Create project', titleLabel: 'Name' },
];

/**
 * WO-2026-13 O-4: the paths the pane offers — **each only when `GET /context` allows it** (the server sets a flag only
 * when the permission is held and at least one place would accept the create). Used by the home screen's buttons and
 * by the forms' route guard, so a path the server does not allow is neither shown nor reachable.
 */
export function allowedConvertPaths(context: OutlookAddinContext | null): ConvertPath[] {
  if (!context) return [];
  return PATHS.filter(p => allows(context, p.kind));
}

export function convertPath(kind: ConvertKind): ConvertPath {
  return PATHS.find(p => p.kind === kind)!;
}

function allows(context: OutlookAddinContext, kind: ConvertKind): boolean {
  switch (kind) {
    case 'action-item': return context.canCreateActionItem === true;
    case 'project-item': return context.canAddToProject === true;
    case 'project': return context.canCreateProject === true;
  }
}
