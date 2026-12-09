import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';

import { DataSyncComponent } from './data-sync.component';
import { DataSyncService } from '../../../services/data-sync.service';
import { ToastService } from '../../../core/services/toast.service';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { DataSyncJob, DataSyncJobRun, DataSyncProbeResult } from '../../../models/data-sync.model';
// Generated from the DTOs with the API's JSON options (apishape F7Fixtures) — not written by hand.
import F7 from './testing/api-fixtures-f7.json';

const clone = <T>(v: unknown): T => JSON.parse(JSON.stringify(v)) as T;
const jobs = () => clone<DataSyncJob[]>(F7.jobs);
const SNAPSHOT = 'Weekly portfolio snapshot';
const EMPLOYEE = 'HR Employee Info Sync';

// WO-2026-12 F-7: the weekly portfolio snapshot on the Data Sync page — its connection test has no column lines
// (it computes its rows), shows the server's note as text; null run counts read "—"; the copy job is unchanged.
describe('DataSyncComponent (WO-2026-12 F-7)', () => {
  let fixture: ComponentFixture<DataSyncComponent>;
  let svc: jasmine.SpyObj<DataSyncService>;
  let el: HTMLElement;

  beforeEach(async () => {
    svc = jasmine.createSpyObj<DataSyncService>('DataSyncService', ['getJobs', 'updateJob', 'runNow', 'probe', 'getRuns']);
    svc.getJobs.and.returnValue(of({ success: true, data: jobs() } as any));
    svc.getRuns.and.returnValue(of({ success: true, data: clone<DataSyncJobRun[]>(F7.snapshotRuns) } as any));

    await TestBed.configureTestingModule({
      imports: [DataSyncComponent],
      providers: [
        provideRouter([]),
        { provide: DataSyncService, useValue: svc },
        { provide: ToastService, useValue: jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'info', 'warning']) },
        {
          provide: PermissionStateService,
          useValue: {
            permissions$: new BehaviorSubject<unknown[]>([]),
            hasPermission: (area: string, action: string) => area === 'DataSync' && (action === 'View' || action === 'Edit'),
          },
        },
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(DataSyncComponent);
    fixture.detectChanges();
    el = fixture.nativeElement;
  });

  function card(name: string): HTMLElement {
    const found = Array.from(el.querySelectorAll<HTMLElement>('.ds-job')).find(c => c.querySelector('h5')?.textContent?.trim() === name);
    expect(found).withContext(name).toBeTruthy();
    return found!;
  }

  function button(scope: HTMLElement, text: string): HTMLButtonElement {
    const found = Array.from(scope.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent?.trim() === text);
    expect(found).withContext(text).toBeTruthy();
    return found!;
  }

  function probeWith(name: string, result: DataSyncProbeResult): HTMLElement {
    svc.probe.and.returnValue(of({ success: true, data: result } as any));
    button(card(name), 'Test connection').click();
    fixture.detectChanges();
    const probe = card(name).querySelector<HTMLElement>('.ds-probe');
    expect(probe).withContext('probe block').toBeTruthy();
    return probe!;
  }

  const text = (e: Element | null) => (e?.textContent ?? '').replace(/\s+/g, ' ').trim();

  it('shows the snapshot probe without column lines and with the note as text', () => {
    const probe = probeWith(SNAPSHOT, clone(F7.snapshotProbe));

    expect(text(probe)).toContain('Source: reachable, 3 rows');
    expect(text(probe)).toContain('Target: reachable, 0 rows');
    expect(probe.querySelector('[data-probe="columns"]')).toBeNull();
    expect(text(probe)).not.toContain('columns will be copied');
    expect(text(probe)).not.toContain('Ignored (source only)');
    expect(text(probe.querySelector('[data-probe="note"]'))).toBe(F7.snapshotProbe.note);
  });

  it('shows a note as text, never as markup', () => {
    const result = clone<DataSyncProbeResult>(F7.snapshotProbe);
    result.note = 'Counts <b>of</b> yours';
    const probe = probeWith(SNAPSHOT, result);

    expect(text(probe.querySelector('[data-probe="note"]'))).toBe('Counts <b>of</b> yours');
    expect(probe.querySelector('[data-probe="note"] b')).toBeNull();
  });

  it('names a missing snapshot table and still leaves the column lines out', () => {
    const probe = probeWith(SNAPSHOT, clone(F7.snapshotProbeTargetMissing));

    expect(text(probe)).toContain(F7.snapshotProbeTargetMissing.targetError);
    expect(probe.querySelector('[data-probe="columns"]')).toBeNull();
    expect(probe.querySelector('[data-probe="note"]')).not.toBeNull();
  });

  it('keeps the column lines of the copy job (no note)', () => {
    const probe = probeWith(EMPLOYEE, clone(F7.employeeProbe));

    expect(text(probe.querySelector('[data-probe="columns"]'))).toBe('18 columns will be copied.');
    expect(text(probe)).toContain('Ignored (source only): legacy_code');
    expect(text(probe)).toContain('Left empty (target only): synced_at');
    expect(probe.querySelector('[data-probe="note"]')).toBeNull();
  });

  it('treats a probe from an older API (no hasColumnMapping) as a copy job', () => {
    const result = clone<DataSyncProbeResult>(F7.employeeProbe);
    delete (result as Partial<DataSyncProbeResult>).hasColumnMapping;
    const probe = probeWith(EMPLOYEE, result);

    expect(text(probe.querySelector('[data-probe="columns"]'))).toBe('18 columns will be copied.');
  });

  it('shows the snapshot job disabled, in Gulf Standard Time, with "—" for its counts', () => {
    const snapshot = card(SNAPSHOT);
    expect(snapshot.classList).toContain('ds-job-disabled');
    expect(text(snapshot.querySelector('.ds-lastrun-metrics'))).toContain('— rows');
    expect(text(snapshot.querySelector('.ds-lastrun-msg'))).toBe('Recorded the week ending Sunday 13 December 2026.');

    button(snapshot, 'Run history').click();
    fixture.detectChanges();
    const rows = Array.from(snapshot.querySelectorAll('.ds-history tbody tr'));
    expect(rows.length).toBe(2);
    expect(rows.map(r => text(r.querySelectorAll('td')[3]))).toEqual(['—', '—']);
    expect(text(rows[1].querySelector('.ds-history-msg'))).toBe('The snapshot run failed. The server log has the details.');
  });

  it('offers the seeded time zone in the dropdown', async () => {
    await fixture.whenStable();
    fixture.detectChanges();
    const selects = Array.from(card(SNAPSHOT).querySelectorAll<HTMLSelectElement>('select'));
    const zone = selects.find(s => Array.from(s.options).some(o => o.value === 'Arabian Standard Time'));
    expect(zone).withContext('time zone select').toBeTruthy();
    expect(zone!.value).toBe('Arabian Standard Time');
    expect(zone!.selectedOptions[0].textContent?.trim()).toBe('Gulf Standard Time (UTC+4, Abu Dhabi)');
  });
});
