import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';

import { ProjectDateConflictsComponent } from './project-date-conflicts.component';
import { ProjectService } from '../../services/project.service';
import { ProjectDateConflicts } from '../../models/project.models';

function report(over: Partial<ProjectDateConflicts> = {}): ProjectDateConflicts {
  return {
    projectId: 'P1',
    projectPlannedStartDate: '2030-06-03T00:00:00Z',
    projectPlannedEndDate: '2030-06-28T00:00:00Z',
    plannedDatesFrozen: false,
    milestonesOutsideProject: [],
    itemsOutsideMilestone: [],
    itemsWithoutMilestone: [],
    conflictCount: 0,
    ...over,
  };
}

// WO-2026-11 P-4 (rule 6): the read-only banner on the project page.
describe('ProjectDateConflictsComponent (WO-2026-11 P-4)', () => {
  let fixture: ComponentFixture<ProjectDateConflictsComponent>;
  let svc: jasmine.SpyObj<ProjectService>;
  let host: HTMLElement;

  async function render(data: ProjectDateConflicts): Promise<void> {
    svc = jasmine.createSpyObj<ProjectService>('ProjectService', ['getDateConflicts']);
    svc.getDateConflicts.and.returnValue(of({ success: true, data } as any));
    await TestBed.configureTestingModule({
      imports: [ProjectDateConflictsComponent],
      providers: [provideRouter([]), { provide: ProjectService, useValue: svc }],
    }).compileComponents();
    fixture = TestBed.createComponent(ProjectDateConflictsComponent);
    fixture.componentRef.setInput('projectId', 'P1');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    host = fixture.nativeElement;
  }

  it('shows nothing when there is nothing to report', async () => {
    await render(report());
    expect(svc.getDateConflicts).toHaveBeenCalledWith('P1');
    expect(host.querySelector('.pdc')).toBeNull();
  });

  it('summarises the conflicts and lists them behind a toggle', async () => {
    await render(report({
      conflictCount: 2,
      milestonesOutsideProject: [{
        milestoneId: 'M1', milestoneCode: 'MS-2026-005', name: 'exec', plannedStartDate: '2030-06-05T00:00:00Z',
        plannedDueDate: '2030-07-12T00:00:00Z', startsBeforeProject: false, endsAfterProject: true,
      }],
      itemsOutsideMilestone: [{
        actionItemId: 'A1', actionId: 'ACT-021', title: 'Draft the scope', plannedStartDate: null,
        plannedEndDate: '2030-06-27T00:00:00Z', milestoneId: 'M2', milestoneCode: 'MS-2026-003', milestoneName: 'Design',
        milestonePlannedStartDate: '2030-06-03T00:00:00Z', milestonePlannedDueDate: '2030-06-14T00:00:00Z',
        startBeforeMilestone: false, startAfterMilestone: false, endBeforeMilestone: false, endAfterMilestone: true,
      }],
    }));

    expect(host.querySelector('.pdc-title')?.textContent).toContain('Planned dates that do not fit');
    expect(host.querySelector('.pdc-summary')?.textContent?.trim())
      .toBe("1 action item outside its milestone, 1 milestone outside the project's planned dates.");
    expect(host.querySelector('.pdc-note')?.textContent).toContain('Nothing was changed automatically.');

    const toggle = host.querySelector('.pdc-toggle') as HTMLButtonElement;
    const details = host.querySelector('#pdc-details') as HTMLElement;
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(details.hidden).toBeTrue();
    toggle.click();
    fixture.detectChanges();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(details.hidden).toBeFalse();
    expect(details.textContent).toContain('ACT-021 Draft the scope');
    expect(details.textContent).toContain('ends after the milestone MS-2026-003 "Design"');
    expect(details.textContent).toContain('ends after the project');
  });

  it('tells a caller who cannot change the dates that only the managers can (WO-2026-11 P-4b)', async () => {
    await render(report({
      plannedDatesFrozen: true, conflictCount: 0,
      itemsWithoutMilestone: [{ actionItemId: 'A9', actionId: 'ACT-099', title: 'Loose', plannedEndDate: '2030-06-10T00:00:00Z' }],
    }));
    expect(host.querySelector('.pdc-summary')?.textContent?.trim()).toBe('1 action item without a milestone.');
    expect(host.querySelector('.pdc-note')?.textContent).toContain("Only the project's managers can change these planned dates");
  });
});
