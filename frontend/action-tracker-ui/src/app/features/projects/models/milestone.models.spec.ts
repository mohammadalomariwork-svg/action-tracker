import { NO_PHASE_LABEL, ProjectPhase, projectPhaseLabel, toProjectPhase } from './milestone.models';

// WO-2026-11 P-4 (AM-1): a milestone's phase is optional — never turned into Initiation.
describe('milestone phase helpers (WO-2026-11 P-4)', () => {
  it('reads the API camelCase string, a number, and nothing as no phase', () => {
    expect(toProjectPhase('execution')).toBe(ProjectPhase.Execution);
    expect(toProjectPhase('monitoringAndControlling')).toBe(ProjectPhase.MonitoringAndControlling);
    expect(toProjectPhase(ProjectPhase.Closing)).toBe(ProjectPhase.Closing);
    expect(toProjectPhase(undefined)).toBeNull();   // the API leaves the property out
    expect(toProjectPhase(null)).toBeNull();
    expect(toProjectPhase('')).toBeNull();
  });

  it('never falls back to Initiation for an unknown value', () => {
    expect(toProjectPhase('somethingElse')).toBeNull();
    expect(toProjectPhase(0)).toBeNull();
    expect(toProjectPhase(9)).toBeNull();
  });

  it('labels a missing phase "No phase"', () => {
    expect(NO_PHASE_LABEL).toBe('No phase');
    expect(projectPhaseLabel(undefined)).toBe('No phase');
    expect(projectPhaseLabel('planning')).toBe('Planning');
    expect(projectPhaseLabel(ProjectPhase.MonitoringAndControlling)).toBe('Monitoring & Controlling');
  });
});
