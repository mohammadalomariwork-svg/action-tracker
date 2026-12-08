import { orgUnitLabel, ownerOrgUnitCreate, ownerOrgUnitPatch } from './owner-org-unit.util';

describe('owner-org-unit.util', () => {
  const A = '1b9d6bcd-bbfd-4b2d-9b5d-ab8dfbbd4bed';
  const B = '6ec0bd7f-11c0-43da-975e-2a8ad9ebae0b';

  it('PUT sends nothing when the unit is unchanged (missing keeps it on the server)', () => {
    expect(ownerOrgUnitPatch(A, A)).toEqual({});
    expect(ownerOrgUnitPatch(A, A.toUpperCase())).toEqual({});
    expect(ownerOrgUnitPatch(null, null)).toEqual({});
    expect(ownerOrgUnitPatch(undefined, '')).toEqual({});
  });

  it('PUT sends the new id when one is chosen, and clearOwnerOrgUnit when it is removed — never both', () => {
    expect(ownerOrgUnitPatch(A, B)).toEqual({ ownerOrgUnitId: B });
    expect(ownerOrgUnitPatch(null, B)).toEqual({ ownerOrgUnitId: B });
    expect(ownerOrgUnitPatch(A, null)).toEqual({ clearOwnerOrgUnit: true });
    expect(ownerOrgUnitPatch(A, '')).toEqual({ clearOwnerOrgUnit: true });
  });

  it('POST sends the chosen unit or nothing', () => {
    expect(ownerOrgUnitCreate(B)).toEqual({ ownerOrgUnitId: B });
    expect(ownerOrgUnitCreate(null)).toEqual({});
    expect(ownerOrgUnitCreate('')).toEqual({});
  });

  it('labels an option by depth, with its code', () => {
    expect(orgUnitLabel({ id: A, name: 'Digital Services', code: 'OC-2', level: 1 })).toBe('Digital Services (OC-2)');
    expect(orgUnitLabel({ id: B, name: 'Enterprise Apps', level: 3 })).toBe('\u00A0'.repeat(6) + '└ Enterprise Apps');
  });
});
