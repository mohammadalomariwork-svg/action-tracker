/**
 * One org unit of `GET /api/projects/org-unit-options` (WO-2026-12 F-6) — `OrgUnitDropdownItemDto`: the live org
 * units in depth-first order, for the project's "Owning org unit" field.
 */
export interface ProjectOrgUnitOption {
  /** Org unit id (a GUID string). */
  id: string;
  name: string;
  /** Short code, e.g. "OC-1"; left out when the unit has none. */
  code?: string | null;
  /** Depth: 1 for a root, 2 for its children … */
  level: number;
}
