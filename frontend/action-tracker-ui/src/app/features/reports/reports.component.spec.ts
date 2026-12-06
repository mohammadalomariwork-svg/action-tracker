import { TestBed } from '@angular/core/testing';
import { NEVER } from 'rxjs';

import { ReportService } from '../../core/services/report.service';
import { API_MANAGEMENT_DASHBOARD } from '../../shared/testing/api-fixtures';
import { provideApi, texts } from '../../shared/testing/api-responder';
import { ReportsComponent } from './reports.component';

// GET /api/workspaces/active-users answers UserDropdownItemDto (id, displayName, email, orgUnitName — null ones left out).
const ACTIVE_USERS = [
  { id: 'u-17', displayName: 'Hessa Al Mansoori', email: 'hessa@example.org', orgUnitName: 'Digital Services' },
  { id: 'u-18', displayName: 'Omar Saeed', email: 'omar@example.org' },
];
const ROUTES = {
  '/dashboard/kpis': API_MANAGEMENT_DASHBOARD['kpis'],
  '/dashboard/status-breakdown': API_MANAGEMENT_DASHBOARD['statusBreakdown'],
  '/workspaces/active-users': ACTIVE_USERS,
};

function render(granted?: string[]) {
  const api = provideApi(ROUTES, {}, granted);
  TestBed.configureTestingModule({ providers: api.providers });
  const f = TestBed.createComponent(ReportsComponent);
  f.detectChanges();
  f.detectChanges();
  return { api, f, host: f.nativeElement as HTMLElement };
}

describe('ReportsComponent', () => {
  it('names the statuses of the distribution', () => {
    const { f } = render();
    expect(texts(f.nativeElement, '.breakdown-label')).toEqual(['To Do', 'In Progress', 'In Review', 'Done', 'Overdue', 'Deferred', 'Cancelled']);
    f.destroy();
  });

  it('offers every active user as assignee (GET /workspaces/active-users) and exports with the one picked', () => {
    const { api, f, host } = render(['Reports.View', 'Reports.Export', 'Workspaces.View']);
    expect(api.requests.some(r => r.url.endsWith('/users/team-members'))).withContext('the route the API lacks').toBeFalse();
    expect(api.requests.filter(r => r.url.endsWith('/workspaces/active-users')).length).toBe(1);
    const select = [...host.querySelectorAll('.filter-field')].find(x => x.textContent!.includes('Assignee'))!.querySelector('select')!;
    expect([...select.options].map(o => [o.value, o.textContent!.trim()])).toEqual(
      [['', 'All Assignees'], ['u-17', 'Hessa Al Mansoori'], ['u-18', 'Omar Saeed']]);

    const exportCsv = spyOn(TestBed.inject(ReportService), 'exportCsv').and.returnValue(NEVER);
    f.componentInstance.filterAssignee.set('u-18');
    f.componentInstance.exportCsv();
    expect(exportCsv).toHaveBeenCalledWith({ assigneeId: 'u-18' });
    f.destroy();
  });

  it('without Workspaces.View it asks for no user list and shows no Assignee filter', () => {
    const { api, f, host } = render(['Reports.View', 'Reports.Export']);
    expect(api.requests.some(r => /active-users|team-members/.test(r.url))).toBeFalse();
    expect(texts(host, '.filter-label')).not.toContain('Assignee');
    expect(texts(host, '.filter-label')).toContain('Status');
    f.destroy();
  });
});
