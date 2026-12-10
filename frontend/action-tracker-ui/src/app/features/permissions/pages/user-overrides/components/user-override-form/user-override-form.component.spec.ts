import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { AreaActionMappingDto } from '../../../../models/permission-catalog.model';
import { PermissionAction, PermissionArea } from '../../../../models/permission.enums';
import { PermissionCatalogService } from '../../../../services/permission-catalog.service';
import { UserPermissionService } from '../../../../services/user-permission.service';
import { UserOverrideFormComponent } from './user-override-form.component';

/** The catalogue's ids of `OutlookAddin.Use` (PermissionCatalogSeeder: area 1000001d, action 20000009). */
const OUTLOOK_USE: AreaActionMappingDto = {
  id: 'm-outlook-use',
  areaId: '1000001d-0000-0000-0000-000000000000',
  areaName: 'OutlookAddin',
  areaDisplayName: 'Outlook Add-in',
  actionId: '20000009-0000-0000-0000-000000000000',
  actionName: 'Use',
  actionDisplayName: 'Use',
};
const ITEMS_VIEW: AreaActionMappingDto = {
  id: 'm-items-view', areaId: 'a-items', areaName: 'ActionItems', areaDisplayName: 'Action Items',
  actionId: 'x-view', actionName: 'View', actionDisplayName: 'View',
};

describe('UserOverrideFormComponent — the Outlook add-in per user (WO-2026-13 O-6)', () => {
  let created: jasmine.Spy;
  const win = window as unknown as { bootstrap?: unknown };
  let hadBootstrap: unknown;

  beforeEach(() => {
    hadBootstrap = win.bootstrap;
    win.bootstrap = { Modal: class { show() { /* no modal in a spec */ } hide() { /* */ } dispose() { /* */ } } };
    created = jasmine.createSpy('createOverride').and.returnValue(of({ success: true, data: null }));
    TestBed.configureTestingModule({
      imports: [UserOverrideFormComponent],
      providers: [
        { provide: UserPermissionService, useValue: { createOverride: created, updateOverride: () => of({ success: true }) } },
        { provide: PermissionCatalogService, useValue: { getMappings: () => of([ITEMS_VIEW, OUTLOOK_USE]) } },
      ],
    });
  });

  afterEach(() => { win.bootstrap = hadBootstrap; });

  function open() {
    const f = TestBed.createComponent(UserOverrideFormComponent);
    f.detectChanges();
    f.componentInstance.openCreate('u-1', 'Test User');
    f.detectChanges();
    return f;
  }

  const select = (host: HTMLElement, name: string) => host.querySelector(`select[formcontrolname="${name}"]`) as HTMLSelectElement;
  const options = (el: HTMLSelectElement) => [...el.options].map(o => o.textContent!.trim());

  it('offers the OutlookAddin area and the Use action', () => {
    const f = open();
    const host = f.nativeElement as HTMLElement;
    expect(options(select(host, 'area'))).toContain('OutlookAddin');
    expect(options(select(host, 'action'))).toContain('Use');
  });

  for (const granted of [true, false]) {
    it(`${granted ? 'grants' : 'withholds'} OutlookAddin.Use for one user with the catalogue's ids`, () => {
      const f = open();
      const host = f.nativeElement as HTMLElement;
      const area = select(host, 'area');
      area.value = String(PermissionArea.OutlookAddin);
      area.dispatchEvent(new Event('change'));
      const action = select(host, 'action');
      action.value = String(PermissionAction.Use);
      action.dispatchEvent(new Event('change'));
      f.componentInstance.form.controls.isGranted.setValue(granted);
      f.componentInstance.submit();
      expect(created).toHaveBeenCalledOnceWith(jasmine.objectContaining({
        userId: 'u-1', areaId: OUTLOOK_USE.areaId, actionId: OUTLOOK_USE.actionId, isGranted: granted,
      }));
      expect(f.componentInstance.error()).toBeNull();
    });
  }
});
