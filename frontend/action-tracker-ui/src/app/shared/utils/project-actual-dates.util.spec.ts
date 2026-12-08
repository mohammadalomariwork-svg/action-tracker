import { ProjectStatus } from '../../features/projects/models/project.models';
import {
  PROJECT_ACTUAL_END_ONLY_WHEN_COMPLETED, projectActualEndPatch, projectActualEndProblem, toDay,
} from './project-actual-dates.util';

// Repeats ProjectActualDatesTests (backend) — the two must change together.
describe('project-actual-dates.util', () => {
  const base = {
    status: ProjectStatus.Completed, previousStatus: ProjectStatus.Active,
    end: '', storedEnd: '', start: '2026-11-02', storedStart: '2026-11-02', today: '2026-12-08',
  };

  it('accepts completing without a date (the server sets today) or with an earlier one', () => {
    expect(projectActualEndProblem(base)).toBeNull();
    expect(projectActualEndProblem({ ...base, end: '2026-12-01' })).toBeNull();
    expect(projectActualEndProblem({ ...base, end: '2026-12-08' })).toBeNull();
  });

  it('refuses a date on a project that is not Completed', () => {
    for (const status of [ProjectStatus.Draft, ProjectStatus.Active, ProjectStatus.OnHold, ProjectStatus.Cancelled]) {
      expect(projectActualEndProblem({ ...base, status, end: '2026-12-01' })).toBe(PROJECT_ACTUAL_END_ONLY_WHEN_COMPLETED);
      expect(projectActualEndProblem({ ...base, status })).toBeNull();
    }
  });

  it('refuses a date after today, with the server wording', () => {
    expect(projectActualEndProblem({ ...base, end: '2026-12-09' }))
      .toBe('The actual end date (2026-12-09) cannot be after today (2026-12-08).');
  });

  it('refuses an end before the actual start when the save sets or moves either date', () => {
    expect(projectActualEndProblem({ ...base, end: '2026-11-01' }))
      .toBe('The actual end date (2026-11-01) cannot be before the actual start date (2026-11-02).');
    // Completing today with an actual start typed in the future.
    expect(projectActualEndProblem({ ...base, start: '2026-12-20', storedStart: '2026-12-20' }))
      .toContain('cannot be before the actual start date (2026-12-20)');
    // Staying Completed, the start moved after the stored end.
    expect(projectActualEndProblem({ ...base, previousStatus: ProjectStatus.Completed, storedEnd: '2026-12-01', start: '2026-12-03' }))
      .toContain('cannot be before');
  });

  it('leaves a stored pair alone when nothing touches it', () => {
    expect(projectActualEndProblem({
      ...base, previousStatus: ProjectStatus.Completed, storedEnd: '2026-11-01', start: '2026-11-05', storedStart: '2026-11-05',
    })).toBeNull();
  });

  it('sends the date only when a Completed project gets a new one', () => {
    expect(projectActualEndPatch(ProjectStatus.Completed, '', '2026-12-01')).toEqual({ actualEndDate: '2026-12-01' });
    expect(projectActualEndPatch(ProjectStatus.Completed, '2026-12-01', '2026-12-01')).toEqual({});
    expect(projectActualEndPatch(ProjectStatus.Completed, '2026-12-01', '')).toEqual({});
    expect(projectActualEndPatch(ProjectStatus.Active, '', '2026-12-01')).toEqual({});
  });

  it('reads the API date as the day', () => {
    expect(toDay('2026-12-08T00:00:00.000Z')).toBe('2026-12-08');
    expect(toDay(null)).toBe('');
  });
});
