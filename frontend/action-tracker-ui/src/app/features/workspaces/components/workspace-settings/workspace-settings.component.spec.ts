import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';

import { provideApi } from '../../../../shared/testing/api-responder';
import { f6 } from '../../../../shared/testing/f6-fixtures';
import { Workspace } from '../../models/workspace.model';
import { HealthThresholdsSectionComponent } from './health-thresholds-section/health-thresholds-section.component';
import { OfficeStaffSectionComponent } from './office-staff-section/office-staff-section.component';
import { WorkspaceSettingsComponent } from './workspace-settings.component';

/**
 * WO-2026-12 F-6 step 2: the page hands the two new sections the server's `canManageSettings` (never a client-side
 * role check) and the office staff section the workspace's own admins and members — the only people it offers.
 * Rule-removal checks of step 2 found these bindings unguarded.
 */
describe('WorkspaceSettingsComponent — the F-6 sections (WO-2026-12 F-6)', () => {
  function render(workspace: Workspace) {
    const api = provideApi({
      [`/workspaces/${workspace.id}`]: workspace,
      '/health-thresholds': f6().thresholdsDefaults,
      '/office-staff': f6().officeStaff,
      '/calendar': null,
    }, { id: workspace.id });
    TestBed.configureTestingModule({ imports: [WorkspaceSettingsComponent], providers: api.providers });
    const fixture = TestBed.createComponent(WorkspaceSettingsComponent);
    fixture.detectChanges();
    fixture.detectChanges();
    const staff = fixture.debugElement.query(By.directive(OfficeStaffSectionComponent))?.componentInstance as OfficeStaffSectionComponent;
    const thresholds = fixture.debugElement.query(By.directive(HealthThresholdsSectionComponent))?.componentInstance as HealthThresholdsSectionComponent;
    return { fixture, staff, thresholds };
  }
  const ids = (people: readonly { userId: string }[]) => people.map(p => p.userId);

  it("hands both sections the server's canManageSettings — true for a workspace's admin", () => {
    const ws = f6().workspaceManaged;
    const { staff, thresholds } = render(ws);
    expect(staff).withContext('Office staff section').toBeTruthy();
    expect(thresholds).withContext('Project health thresholds section').toBeTruthy();
    expect(staff.canManage()).toBeTrue();
    expect(thresholds.canManage()).toBeTrue();
    expect(staff.workspaceId()).toBe(ws.id);
    expect(thresholds.workspaceId()).toBe(ws.id);
  });

  it('hands both sections canManage false when the server says the caller may not manage the workspace', () => {
    const { fixture, staff, thresholds } = render(f6().workspaceReadOnly);
    expect(staff.canManage()).toBeFalse();
    expect(thresholds.canManage()).toBeFalse();
    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('app-office-staff-section form')).withContext('no add form').toBeNull();
    expect(host.querySelector('app-health-thresholds-section form')).withContext('no thresholds form').toBeNull();
  });

  it("gives the office staff section the workspace's own admins and members, so it offers exactly them", () => {
    const ws = f6().workspaceManaged;
    const { staff } = render(ws);
    expect(ids(staff.admins())).toEqual(ids(ws.admins));
    expect(ids(staff.members())).toEqual(ids(ws.members));
    // Listed already: u-chief (officeStaff). Offered: the admin and the other member, by name.
    expect(ids(staff.candidates())).toEqual(['u-member', 'u-admin']);
  });
});
