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
/** WO-2026-14 MM-4: the catalogue's ids of `DocumentAi.View` / `.Edit` (PermissionCatalogSeeder: area 1000001e, actions 20000001 / 20000003). */
const DOCUMENT_AI_VIEW: AreaActionMappingDto = {
  id: 'm-docai-view', areaId: '1000001e-0000-0000-0000-000000000000', areaName: 'DocumentAi', areaDisplayName: 'AI Document Parsing',
  actionId: '20000001-0000-0000-0000-000000000000', actionName: 'View', actionDisplayName: 'View',
};
const DOCUMENT_AI_EDIT: AreaActionMappingDto = {
  id: 'm-docai-edit', areaId: '1000001e-0000-0000-0000-000000000000', areaName: 'DocumentAi', areaDisplayName: 'AI Document Parsing',
  actionId: '20000003-0000-0000-0000-000000000000', actionName: 'Edit', actionDisplayName: 'Edit',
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
        { provide: PermissionCatalogService, useValue: { getMappings: () => of([ITEMS_VIEW, OUTLOOK_USE, DOCUMENT_AI_VIEW, DOCUMENT_AI_EDIT]) } },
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

  it('offers the DocumentAi area (WO-2026-14 MM-4)', () => {
    const f = open();
    expect(options(select(f.nativeElement as HTMLElement, 'area'))).toContain('DocumentAi');
  });

  for (const [action, mapping] of [[PermissionAction.View, DOCUMENT_AI_VIEW], [PermissionAction.Edit, DOCUMENT_AI_EDIT]] as const) {
    it(`grants DocumentAi.${mapping.actionName} for one user with the catalogue's ids (WO-2026-14 MM-4)`, () => {
      const f = open();
      const host = f.nativeElement as HTMLElement;
      const area = select(host, 'area');
      area.value = String(PermissionArea.DocumentAi);
      area.dispatchEvent(new Event('change'));
      const act = select(host, 'action');
      act.value = String(action);
      act.dispatchEvent(new Event('change'));
      f.componentInstance.form.controls.isGranted.setValue(true);
      f.componentInstance.submit();
      expect(created).toHaveBeenCalledOnceWith(jasmine.objectContaining({
        userId: 'u-1', areaId: mapping.areaId, actionId: mapping.actionId, isGranted: true,
      }));
      expect(f.componentInstance.error()).toBeNull();
    });
  }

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
