import { ProjectOrgUnitOption } from '../../models/project-org-unit-option.model';

/**
 * The project's owning org unit (WO-2026-12 F-6, AM-1) — what the project forms send. The server: POST takes an id
 * or nothing; PUT **missing keeps** the stored one, an id sets it (a live org unit), `clearOwnerOrgUnit: true`
 * removes it, both together is 400. Every project form sends only what changed, so a screen that does not show the
 * field never clears it.
 */
export interface OwnerOrgUnitPatch {
  ownerOrgUnitId?: string;
  clearOwnerOrgUnit?: true;
}

const norm = (id: string | null | undefined) => (id ?? '').trim().toLowerCase();

/** PUT: the field's value against the project's stored one — {} when unchanged. */
export function ownerOrgUnitPatch(stored: string | null | undefined, value: string | null | undefined): OwnerOrgUnitPatch {
  if (norm(stored) === norm(value)) return {};
  return value ? { ownerOrgUnitId: value } : { clearOwnerOrgUnit: true };
}

/** POST: the chosen unit, or nothing. */
export function ownerOrgUnitCreate(value: string | null | undefined): OwnerOrgUnitPatch {
  return value ? { ownerOrgUnitId: value } : {};
}

/** The option's text, indented by depth (the list is depth-first), with its code. */
export function orgUnitLabel(o: ProjectOrgUnitOption): string {
  const indent = '\u00A0\u00A0\u00A0'.repeat(Math.max(0, o.level - 1));
  return `${indent}${o.level > 1 ? '└ ' : ''}${o.name}${o.code ? ` (${o.code})` : ''}`;
}
