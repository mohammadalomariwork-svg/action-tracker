import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';

import { ProjectScheduleChangesComponent } from './project-schedule-changes.component';
import { ProjectService } from '../../services/project.service';
import { ProjectScheduleChange, ProjectScheduleChanges } from '../../models/project.models';

function change(over: Partial<ProjectScheduleChange> = {}): ProjectScheduleChange {
  return {
    id: 'C' + Math.random(), recordType: 'actionItem', recordId: 'A1', recordCode: 'ACT-001', recordName: 'Write the spec',
    recordAvailable: true, oldStartDate: '2030-06-03T00:00:00Z', oldEndDate: '2030-06-14T00:00:00Z',
    newStartDate: '2030-06-03T00:00:00Z', newEndDate: '2030-06-19T00:00:00Z', startShiftDays: 0, endShiftDays: 5,
    changedByUserId: 'u1', changedByName: 'Lead PM', changedAt: '2030-06-01T10:00:00Z', reason: 'Supplier late',
    cause: 'direct', workflowRequestId: null, ...over,
  };
}

// WO-2026-11 P-4b (rule 6): the "Schedule changes" card on the project page.
describe('ProjectScheduleChangesComponent (WO-2026-11 P-4b)', () => {
  let fixture: ComponentFixture<ProjectScheduleChangesComponent>;
  let svc: jasmine.SpyObj<ProjectService>;
  let host: HTMLElement;

  async function render(data: ProjectScheduleChanges): Promise<void> {
    svc = jasmine.createSpyObj<ProjectService>('ProjectService', ['getScheduleChanges']);
    svc.getScheduleChanges.and.returnValue(of({ success: true, data } as any));
    await TestBed.configureTestingModule({
      imports: [ProjectScheduleChangesComponent],
      providers: [provideRouter([]), { provide: ProjectService, useValue: svc }],
    }).compileComponents();
    fixture = TestBed.createComponent(ProjectScheduleChangesComponent);
    fixture.componentRef.setInput('projectId', 'P1');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  it('explains when the baseline is taken before there is one', async () => {
    await render({ projectId: 'P1', hasBaseline: false, changes: [] });
    expect(svc.getScheduleChanges).toHaveBeenCalledWith('P1');
    expect(host.querySelector('.psc-empty')?.textContent).toContain('when the project is approved');
    expect(host.querySelector('table')).toBeNull();
  });

  it('lists each change with old → new dates, who, the reason and the cause, linking live records only', async () => {
    await render({
      projectId: 'P1', hasBaseline: true, baselinePlannedStartDate: '2030-06-03T00:00:00Z', baselinePlannedEndDate: '2030-06-28T00:00:00Z',
      changes: [
        change(),
        change({ recordType: 'milestone', recordId: 'M1', recordCode: 'MS-1', recordName: 'General', cause: 'widenedForItem',
                 reason: null, endShiftDays: 2, recordAvailable: false }),
      ],
    });
    const rows = host.querySelectorAll('tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('Lead PM');
    expect(rows[0].textContent).toContain('Supplier late');
    expect(rows[0].textContent).toContain('+5 days');
    expect(rows[0].querySelector('a')?.getAttribute('href')).toBe('/actions/A1/view');
    expect(rows[1].querySelector('a')).toBeNull();
    expect(rows[1].textContent).toContain('Widened to hold an action item');
    expect(host.querySelector('.psc-baseline')?.textContent).toContain('Baseline');
  });

  it('shows the latest ten and the rest behind a toggle', async () => {
    const changes = Array.from({ length: 12 }, (_, i) => change({ id: 'C' + i }));
    await render({ projectId: 'P1', hasBaseline: true, baselinePlannedEndDate: '2030-06-28T00:00:00Z', changes });
    expect(host.querySelectorAll('tbody tr').length).toBe(10);
    const toggle = host.querySelector<HTMLButtonElement>('.psc-toggle')!;
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    toggle.click();
    fixture.detectChanges();
    expect(host.querySelectorAll('tbody tr').length).toBe(12);
  });
});
