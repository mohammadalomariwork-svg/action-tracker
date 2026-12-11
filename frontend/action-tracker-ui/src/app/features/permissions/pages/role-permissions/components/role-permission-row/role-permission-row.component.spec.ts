import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { PermissionAction, PermissionArea } from '../../../../models/permission.enums';
import { RolePermissionDto } from '../../../../models/role-permission.model';
import { RolePermissionRowComponent, ToggleChangeEvent } from './role-permission-row.component';

@Component({
  standalone: true,
  imports: [RolePermissionRowComponent],
  template: `<table><tbody><tr app-role-permission-row [area]="area" [permissionMap]="map()" (toggleChanged)="events.push($event)"></tr></tbody></table>`,
})
class HostComponent {
  readonly area = PermissionArea.OutlookAddin;
  readonly map = signal(new Map<string, RolePermissionDto>([['OutlookAddin:Use', {} as RolePermissionDto]]));
  readonly events: ToggleChangeEvent[] = [];
}

/** WO-2026-14 MM-4: the DocumentAi area, granted View only. */
@Component({
  standalone: true,
  imports: [RolePermissionRowComponent],
  template: `<table><tbody><tr app-role-permission-row [area]="area" [permissionMap]="map()" (toggleChanged)="events.push($event)"></tr></tbody></table>`,
})
class DocumentAiHostComponent {
  readonly area = PermissionArea.DocumentAi;
  readonly map = signal(new Map<string, RolePermissionDto>([['DocumentAi:View', {} as RolePermissionDto]]));
  readonly events: ToggleChangeEvent[] = [];
}

describe('RolePermissionRowComponent — the DocumentAi area (WO-2026-14 MM-4)', () => {
  it('offers exactly View and Edit, shows the role\'s grants, and reports a change', () => {
    const f = TestBed.createComponent(DocumentAiHostComponent);
    f.detectChanges();
    const host = f.nativeElement as HTMLElement;
    expect(host.querySelector('.perm-area-cell')!.textContent!.trim()).toBe('DocumentAi');
    const switches = [...host.querySelectorAll<HTMLInputElement>('input.perm-switch')];
    const cells = [...host.querySelectorAll('td.perm-toggle-cell')];
    expect(switches.map(s => cells.indexOf(s.closest('td')!))).toEqual([PermissionAction.View, PermissionAction.Edit]);
    expect(switches.map(s => s.checked)).toEqual([true, false]);

    switches[1].checked = true;
    switches[1].dispatchEvent(new Event('change'));
    expect(f.componentInstance.events).toEqual([{ area: PermissionArea.DocumentAi, action: PermissionAction.Edit, checked: true }]);
  });
});

describe('RolePermissionRowComponent — the OutlookAddin area (WO-2026-13 O-6)', () => {
  it('offers exactly one switch, Use, shows the role\'s grant, and reports a change', () => {
    const f = TestBed.createComponent(HostComponent);
    f.detectChanges();
    const host = f.nativeElement as HTMLElement;
    expect(host.querySelector('.perm-area-cell')!.textContent!.trim()).toBe('OutlookAddin');
    const switches = [...host.querySelectorAll<HTMLInputElement>('input.perm-switch')];
    expect(switches.length).toBe(1);
    const cells = [...host.querySelectorAll('td.perm-toggle-cell')];
    expect(cells.indexOf(switches[0].closest('td')!)).toBe(PermissionAction.Use);
    expect(switches[0].checked).toBeTrue();

    switches[0].checked = false;
    switches[0].dispatchEvent(new Event('change'));
    expect(f.componentInstance.events).toEqual([{ area: PermissionArea.OutlookAddin, action: PermissionAction.Use, checked: false }]);
  });
});
