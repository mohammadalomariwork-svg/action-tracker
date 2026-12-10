import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';

import { provideApi } from '../../../../shared/testing/api-responder';
import { f6 } from '../../../../shared/testing/f6-fixtures';
import { Workspace } from '../../models/workspace.model';
import { HealthThresholdsSectionComponent } from './health-thresholds-section/health-thresholds-section.component';
import { OfficeStaffSectionComponent } from './office-staff-section/office-staff-section.component';
import { WorkspaceSettingsComponent } from './workspace-settings.component';
import { LinkedStrategiesSectionComponent } from './linked-strategies-section/linked-strategies-section.component';
import { st2 } from '../../../../shared/testing/st2-fixtures';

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

/**
 * WO-2026-15 ST-2: "Linked strategies" replaces "Linked Strategic Plan" — the page hands the section the workspace's
 * links from its own response, the server's `canManageSettings`, and the workspace id; nothing on the page calls the
 * old single-plan route or sends a plan with the workspace's own PUT.
 */
describe('WorkspaceSettingsComponent — Linked strategies (WO-2026-15 ST-2)', () => {
  function render(workspace: Workspace) {
    const api = provideApi({
      [`/workspaces/${workspace.id}`]: workspace,
      '/strategies': st2().strategies,
      '/calendar': null,
    }, { id: workspace.id });
    TestBed.configureTestingModule({ imports: [WorkspaceSettingsComponent], providers: api.providers });
    const fixture = TestBed.createComponent(WorkspaceSettingsComponent);
    fixture.detectChanges();
    fixture.detectChanges();
    const section = fixture.debugElement.query(By.directive(LinkedStrategiesSectionComponent))
      ?.componentInstance as LinkedStrategiesSectionComponent;
    return { fixture, section, requests: api.requests };
  }
  const ids = (links: readonly { strategicPlanId: string }[] | null | undefined) => (links ?? []).map(l => l.strategicPlanId);

  it("hands the section the workspace's links, its id and the server's canManageSettings — true for an admin", () => {
    const ws = st2().workspaceManaged;
    const { fixture, section, requests } = render(ws);
    expect(section).withContext('Linked strategies section').toBeTruthy();
    expect(section.workspaceId()).toBe(ws.id);
    expect(section.canManage()).toBeTrue();
    expect(ids(section.initial())).toEqual(ids(ws.strategicPlans));
    expect(ids(section.items())).toEqual(ids(ws.strategicPlans));
    const host = fixture.nativeElement as HTMLElement;
    expect(host.textContent).not.toContain('Linked Strategic Plan');
    expect(requests.some(r => /\/strategy$/.test(r.url))).withContext('the old single-plan route').toBeFalse();
  });

  it("hands the section canManage false when the server says the caller may not manage the workspace", () => {
    const { fixture, section } = render(st2().workspaceReadOnly);
    expect(section.canManage()).toBeFalse();
    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('#lsPlan')).withContext('no add form').toBeNull();
    expect(host.querySelectorAll('app-linked-strategies-section .ls__item').length).toBe(3);
  });

  it("sends no strategic plan with the workspace's own PUT (adding an admin)", () => {
    const ws = st2().workspaceManaged;
    const { fixture, requests } = render(ws);
    const c = fixture.componentInstance as unknown as {
      selectedAdminUserIds: string[]; availableAdmins: { id: string; displayName: string }[]; onAddAdmins(): void;
    };
    c.availableAdmins = [{ id: 'u-new', displayName: 'New Admin' }];
    c.selectedAdminUserIds = ['u-new'];
    c.onAddAdmins();
    const put = [...requests].reverse().find(r => r.method === 'PUT' && r.url.endsWith(`/workspaces/${ws.id}`));
    expect(put).withContext('the workspace PUT').toBeDefined();
    expect(Object.keys(put!.body as object).filter(k => /strategicPlan/i.test(k))).toEqual([]);
  });
});
