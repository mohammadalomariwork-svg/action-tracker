import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { API_MANAGEMENT_DASHBOARD } from '../../../shared/testing/api-fixtures';
import { ManagementDashboardComponent } from './management-dashboard.component';

describe('ManagementDashboardComponent — badges read the JSON the API sends', () => {
  it('Recent Activity (PascalCase names) and the Critical & High table (camelCase strings + codes) show names, none Unknown', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(ManagementDashboardComponent);
    f.detectChanges();
    http.expectOne(r => r.url.endsWith('/dashboard/management')).flush({ success: true, data: API_MANAGEMENT_DASHBOARD });
    http.match(r => r.url.endsWith('/workspaces/summary')).forEach(r => r.flush({ success: false }, { status: 500, statusText: 'x' }));
    f.detectChanges();

    const read = (sel: string) => [...(f.nativeElement as HTMLElement).querySelectorAll(sel)].map(e => e.textContent!.trim());
    expect(read('ul.timeline app-status-badge .badge')).toEqual(['To Do', 'In Progress', 'In Review', 'Done', 'Overdue']);
    // criticalActions = High / Critical items not Done: In Review (High) and Cancelled (High)
    expect(read('table.crit-table app-status-badge .badge')).toEqual(['In Review', 'Cancelled']);
    expect(read('table.crit-table app-priority-badge .badge')).toEqual(['High', 'High']);
    expect(f.componentInstance.doughnutData.labels).toEqual(['To Do', 'In Progress', 'In Review', 'Done', 'Overdue', 'Deferred', 'Cancelled']);
    f.destroy();
  });
});
