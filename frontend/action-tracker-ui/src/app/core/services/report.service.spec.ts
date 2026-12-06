import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { ReportService } from './report.service';

describe('ReportService', () => {
  it('exports through GET /api/reports/export-csv (the API has no /reports/export/csv) with the filled filters only', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    let blob: Blob | undefined;
    TestBed.inject(ReportService).exportCsv({ assigneeId: 'u-18', status: '', priority: null, dateFrom: '2026-12-01' }).subscribe(b => blob = b);

    const req = http.expectOne(r => r.url.endsWith('/reports/export-csv'));
    expect(req.request.method).toBe('GET');
    expect(req.request.responseType).toBe('blob');
    expect(req.request.params.keys()).toEqual(['assigneeId', 'dateFrom']);
    expect(req.request.params.get('assigneeId')).toBe('u-18');
    req.flush(new Blob(['﻿Id,Title\n'], { type: 'text/csv' }));
    expect(blob).toEqual(jasmine.any(Blob));
    http.verify();
  });
});
