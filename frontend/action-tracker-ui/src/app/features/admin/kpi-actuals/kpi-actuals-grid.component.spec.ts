import { TestBed } from '@angular/core/testing';

import { API_KPI_ACTUAL_GRID } from '../../../shared/testing/api-fixtures';
import { provideApi, texts } from '../../../shared/testing/api-responder';
import { KpiActualsGridComponent } from './kpi-actuals-grid.component';

describe('KpiActualsGridComponent — reads the enums the API sends', () => {
  it('shows each status by name, keeps a draft editable and an approved one with its achievement; History sends the period type as a number', () => {
    const api = provideApi({ '/grid': API_KPI_ACTUAL_GRID, '/history': [] }, { kpiId: 'K1', targetId: 'T1' });
    // Unknown properties: the page's buttons still use `*hasPermission`, which does not exist (status.md section 21).
    TestBed.configureTestingModule({ providers: api.providers, errorOnUnknownProperties: false });
    const f = TestBed.createComponent(KpiActualsGridComponent);
    f.detectChanges();
    f.detectChanges();
    const host = f.nativeElement as HTMLElement;

    const rows = [...host.querySelectorAll<HTMLTableRowElement>('tbody tr')];   // Q1 approved, Q2 pending, Q3 draft, Q4 nothing yet
    expect(rows.map(r => r.cells[5].textContent!.trim())).toEqual(['Approved', 'Pending Approval', 'Draft', '—']);
    expect(rows.map(r => r.querySelector('.badge')?.className)).toEqual(
      ['badge bg-success text-white', 'badge bg-warning text-dark', 'badge bg-secondary text-white', undefined]);
    expect(rows.map(r => !!r.querySelector('input[type="number"]'))).withContext('editable').toEqual([false, false, true, true]);
    expect(texts(host, 'tbody tr td:nth-child(7)')).toEqual(['98.48%', '—', '—', '—']);

    f.componentInstance.openHistory(f.componentInstance.rows()[0]);
    const history = api.requests.find(r => r.url.endsWith('/history'))!;
    expect(history.params.get('periodType')).toBe('0');
    f.destroy();
  });
});
