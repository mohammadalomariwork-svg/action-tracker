import {
  DEPENDENCY_NOTE_TOO_LONG, DEPENDENCY_PREDECESSOR_REQUIRED, DEPENDENCY_SELF_LINK, EMPTY_DEPENDENCY_FORM,
  dependencyProblems, endName, isSelfLink, slackLabel, toDependencyInput,
} from './project-dependency.util';
import { DependencyEnd } from '../../models/project-dependency.model';
import { ProjectStatus } from '../../features/projects/models/project.models';

// WO-2026-12 F-4: the client copy of ProjectDependencyRules (EnsureNote, IsSelfLink, the
// "choose the project" check) — the server's tests use the same cases (DependencyRulesTests).
describe('project-dependency.util (WO-2026-12 F-4)', () => {
  const THIS = 'P-this';

  describe('isSelfLink — the server\'s ProjectDependencyRules.IsSelfLink', () => {
    it('two different projects are never a self-link, whatever the milestones', () => {
      expect(isSelfLink({ projectId: 'A', milestoneId: null }, { projectId: 'B', milestoneId: null })).toBeFalse();
      expect(isSelfLink({ projectId: 'A', milestoneId: 'm1' }, { projectId: 'B', milestoneId: 'm1' })).toBeFalse();
    });

    it('inside one project only milestone → another milestone is allowed', () => {
      expect(isSelfLink({ projectId: 'A', milestoneId: null }, { projectId: 'A', milestoneId: null })).toBeTrue();
      expect(isSelfLink({ projectId: 'A', milestoneId: 'm1' }, { projectId: 'A', milestoneId: null })).toBeTrue();
      expect(isSelfLink({ projectId: 'A', milestoneId: null }, { projectId: 'A', milestoneId: 'm1' })).toBeTrue();
      expect(isSelfLink({ projectId: 'A', milestoneId: 'm1' }, { projectId: 'A', milestoneId: 'm1' })).toBeTrue();
      expect(isSelfLink({ projectId: 'A', milestoneId: 'm1' }, { projectId: 'A', milestoneId: 'm2' })).toBeFalse();
    });
  });

  describe('dependencyProblems', () => {
    it('asks for the project first', () => {
      expect(dependencyProblems({ ...EMPTY_DEPENDENCY_FORM }, THIS)).toEqual([DEPENDENCY_PREDECESSOR_REQUIRED]);
    });

    it('another project is fine with or without milestones', () => {
      expect(dependencyProblems({ ...EMPTY_DEPENDENCY_FORM, predecessorProjectId: 'B' }, THIS)).toEqual([]);
      expect(dependencyProblems({ ...EMPTY_DEPENDENCY_FORM, predecessorProjectId: 'B', predecessorMilestoneId: 'b1', successorMilestoneId: 'm1' }, THIS)).toEqual([]);
    });

    it('this project needs two different milestones', () => {
      expect(dependencyProblems({ ...EMPTY_DEPENDENCY_FORM, predecessorProjectId: THIS }, THIS)).toEqual([DEPENDENCY_SELF_LINK]);
      expect(dependencyProblems({ ...EMPTY_DEPENDENCY_FORM, predecessorProjectId: THIS, predecessorMilestoneId: 'm1' }, THIS)).toEqual([DEPENDENCY_SELF_LINK]);
      expect(dependencyProblems({ ...EMPTY_DEPENDENCY_FORM, predecessorProjectId: THIS, successorMilestoneId: 'm1' }, THIS)).toEqual([DEPENDENCY_SELF_LINK]);
      expect(dependencyProblems({ ...EMPTY_DEPENDENCY_FORM, predecessorProjectId: THIS, predecessorMilestoneId: 'm1', successorMilestoneId: 'm1' }, THIS)).toEqual([DEPENDENCY_SELF_LINK]);
      expect(dependencyProblems({ ...EMPTY_DEPENDENCY_FORM, predecessorProjectId: THIS, predecessorMilestoneId: 'm1', successorMilestoneId: 'm2' }, THIS)).toEqual([]);
    });

    it('the note: 500 characters after trimming, 501 refused (the server\'s word for word)', () => {
      const base = { ...EMPTY_DEPENDENCY_FORM, predecessorProjectId: 'B' };
      expect(dependencyProblems({ ...base, note: '  ' + 'x'.repeat(500) + '  ' }, THIS)).toEqual([]);
      expect(dependencyProblems({ ...base, note: 'x'.repeat(501) }, THIS)).toEqual([DEPENDENCY_NOTE_TOO_LONG]);
      expect(DEPENDENCY_NOTE_TOO_LONG).toBe('Note must be 500 characters or fewer.');
    });
  });

  it('toDependencyInput leaves out what was not chosen and trims the note', () => {
    expect(toDependencyInput({ ...EMPTY_DEPENDENCY_FORM, predecessorProjectId: 'B', note: '   ' }))
      .toEqual({ predecessorProjectId: 'B' });
    expect(toDependencyInput({ predecessorProjectId: 'B', predecessorMilestoneId: 'b1', successorMilestoneId: 'm1', note: '  Needs SSO  ' }))
      .toEqual({ predecessorProjectId: 'B', predecessorMilestoneId: 'b1', successorMilestoneId: 'm1', note: 'Needs SSO' });
  });

  it('slackLabel says the server\'s number in words (negative = conflict, at least one day)', () => {
    expect(slackLabel(5, false)).toBe('5 working days of slack');
    expect(slackLabel(1, false)).toBe('1 working day of slack');
    expect(slackLabel(0, false)).toBe('No slack');
    expect(slackLabel(-1, true)).toBe('Conflict: overlaps by 1 working day');
    expect(slackLabel(-3, true)).toBe('Conflict: overlaps by 3 working days');
  });

  it('endName names the milestone when there is one, else the project', () => {
    const project: DependencyEnd = { projectId: 'B', projectCode: 'PRJ-1', projectName: 'Portal', projectStatus: ProjectStatus.Active, date: '2027-01-01T00:00:00.000Z' };
    expect(endName(project)).toBe('PRJ-1 Portal');
    expect(endName({ ...project, milestoneId: 'm', milestoneCode: 'MS-002', milestoneName: 'Design' })).toBe('MS-002 Design');
  });
});
