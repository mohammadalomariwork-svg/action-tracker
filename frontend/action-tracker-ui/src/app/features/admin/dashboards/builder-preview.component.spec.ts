import { ComponentFixture, TestBed, fakeAsync, flush, tick } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { Router } from '@angular/router';

import { DashboardBodyComponent } from '../../dashboard/dashboard-view/dashboard-body.component';

import { BuilderLookups } from './builder-lookups';
import { BuilderPreviewComponent } from './builder-preview.component';
import { draftFrom } from './dashboard-draft';
import { ALL_DM, FakeApi, LOOKUPS, fakeDashboardsApi } from './testing/fake-dashboards-api';

describe('BuilderPreviewComponent (WO-2026-11 D-4)', () => {
  let api: FakeApi;
  let fixture: ComponentFixture<BuilderPreviewComponent>;
  let host: HTMLElement;

  function render(granted: readonly string[] = [...ALL_DM, ...LOOKUPS]): void {
    api = fakeDashboardsApi(granted);
    TestBed.configureTestingModule({ imports: [BuilderPreviewComponent], providers: [...api.providers, BuilderLookups] });
    TestBed.inject(BuilderLookups).load();
    fixture = TestBed.createComponent(BuilderPreviewComponent);
    fixture.componentRef.setInput('draft', draftFrom(api.fixtures.detail));
    fixture.componentRef.setInput('dashboardId', api.fixtures.detail.id);
    host = fixture.nativeElement;
    fixture.detectChanges();
  }

  const text = () => host.textContent!.replace(/\s+/g, ' ');
  const previews = () => api.requests.filter(r => r.url.includes('/admin/dashboards/preview'));

  it('draws the draft with the administrator\'s own figures and says so', fakeAsync(() => {
    render();
    tick(300);
    fixture.detectChanges();
    expect(previews().length).toBe(1);
    expect('as' in (previews()[0].body as object)).toBeFalse();
    expect((previews()[0].body as { dashboardId: string }).dashboardId).toBe(api.fixtures.detail.id);
    expect(text()).toContain('Figures are yours (Admin Person)');
    flush();
  }));

  it('as a user: their layout, the reasons for what is missing, and still only the administrator\'s figures', fakeAsync(() => {
    render();
    tick(300);
    const preview = fixture.componentInstance;
    preview.setMode('user');
    preview.person.set([{ userId: 'u-17', fullName: 'Hessa Al Mansoori' }]);
    fixture.detectChanges();
    tick(300);
    fixture.detectChanges();

    const last = previews().at(-1)!;
    expect((last.body as { as: unknown }).as).toEqual({ targetType: 'user', targetId: 'u-17' });
    expect(text()).toContain('Layout for Hessa Al Mansoori — figures are yours (Admin Person), not theirs.');
    expect(text()).toContain('Hessa Al Mansoori gets this dashboard as a tab.');
    expect([...host.querySelectorAll('.bp-tab')].map(t => t.textContent!.trim())).toEqual(['Unit performance (this dashboard)', 'Overview']);
    expect(text()).toContain('Not in its audience');
    expect(text()).toContain('Lacks its permission (ManagementDashboard.View)');
    // Nothing else is ever asked for: no data route of a dashboard, no request about the person previewed.
    const other = api.requests.filter(r => !r.url.includes('/admin/dashboards/preview')
      && !/\/(roles|workspaces|admin\/user-groups|dashboards\/widget-catalog)$/.test(r.url.split('?')[0]));
    expect(other.map(r => r.method + ' ' + r.url)).toEqual([]);
    flush();
  }));

  it('a widget whose figures the administrator may not see is drawn as a titled note', fakeAsync(() => {
    render();
    tick(300);
    fixture.detectChanges();
    expect(text()).toContain("You don't hold the Dashboard.View permission, so this preview cannot show its figures.");
    flush();
  }));

  it('is look only: a click on a figure never reaches the widget', fakeAsync(() => {
    render();
    const router = TestBed.inject(Router);
    const navigate = spyOn(router, 'navigate').and.resolveTo(true);
    const navigateByUrl = spyOn(router, 'navigateByUrl').and.resolveTo(true);
    tick(300);
    fixture.detectChanges();
    const button = host.querySelector<HTMLButtonElement>('.bp-dash button')!;
    expect(button).withContext('a stat card of the drawn dashboard').not.toBeNull();
    const body = fixture.debugElement.query(By.directive(DashboardBodyComponent)).componentInstance as DashboardBodyComponent;
    let drills = 0;
    body.drill.subscribe(() => drills++);
    const before = api.requests.length;
    button.click();
    fixture.detectChanges();
    expect(drills).withContext('the click never reached the widget').toBe(0);
    expect(text()).toContain('This is a preview — lists behind figures open on the dashboard itself');
    expect(navigate).not.toHaveBeenCalled();
    expect(navigateByUrl).not.toHaveBeenCalled();
    expect(api.requests.length).toBe(before);
    flush();
  }));

  it('without Roles.View or UserManagement.View the person choices are off, with the reason', fakeAsync(() => {
    render(ALL_DM);
    tick(300);
    fixture.detectChanges();
    const radios = [...host.querySelectorAll<HTMLInputElement>('input[name="bp-mode"]')];
    expect(radios.find(r => r.value === 'role')!.disabled).toBeTrue();
    expect(radios.find(r => r.value === 'user')!.disabled).toBeTrue();
    expect(text()).toContain('Choosing roles needs the Roles.View permission.');
    flush();
  }));
});
