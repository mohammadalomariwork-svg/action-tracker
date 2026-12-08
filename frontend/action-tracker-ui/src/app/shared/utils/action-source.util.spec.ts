import { ActionSource } from '../../core/models/action-item.model';
import {
  ACTION_SOURCE_OPTIONS, SOURCE_REFERENCE_TOO_LONG, actionSourceCells, actionSourceCreate, actionSourceFormOf,
  actionSourceLabel, actionSourceProblem, actionSourcePatch, emptyActionSourceForm, sourceDateAfterTodayMessage,
  toActionSource,
} from './action-source.util';

// Client copy of ActionItemSourceRules (WO-2026-12 F-5) — the two must change together.
describe('action-source.util (WO-2026-12 F-5)', () => {
  const today = '2026-12-08';

  it('offers the four sources in the server order with its labels', () => {
    expect(ACTION_SOURCE_OPTIONS.map(o => o.value))
      .toEqual([ActionSource.Manual, ActionSource.Meeting, ActionSource.Email, ActionSource.ProjectMilestone]);
    expect(ACTION_SOURCE_OPTIONS.map(o => o.label)).toEqual(['Manual', 'Meeting', 'E-mail', 'Project milestone']);
  });

  it('reads the API name, the code or nothing; Manual when missing or unknown', () => {
    expect(toActionSource('meeting')).toBe(ActionSource.Meeting);
    expect(toActionSource('projectMilestone')).toBe(ActionSource.ProjectMilestone);
    expect(toActionSource(2)).toBe(ActionSource.Email);
    expect(toActionSource('3')).toBe(ActionSource.ProjectMilestone);
    expect(toActionSource(undefined)).toBe(ActionSource.Manual);
    expect(toActionSource(null)).toBe(ActionSource.Manual);
    expect(toActionSource(9)).toBe(ActionSource.Manual);
    expect(toActionSource('Meeting')).toBe(ActionSource.Manual, 'the API sends camelCase names');
    expect(toActionSource('')).toBe(ActionSource.Manual);
    expect(actionSourceLabel('email')).toBe('E-mail');
    expect(actionSourceLabel(undefined)).toBe('Manual');
  });

  it('turns a stored item into a form (date as yyyy-MM-dd)', () => {
    expect(actionSourceFormOf({ source: 'meeting', sourceCode: ActionSource.Meeting,
      sourceReference: 'MoM 03-Nov', sourceDate: '2026-11-03T00:00:00.000Z' }))
      .toEqual({ source: ActionSource.Meeting, reference: 'MoM 03-Nov', date: '2026-11-03' });
    // An item from before F-5 (or a response without the fields) reads Manual.
    expect(actionSourceFormOf({})).toEqual({ source: ActionSource.Manual, reference: '', date: '' });
    expect(actionSourceFormOf(null)).toEqual({ source: ActionSource.Manual, reference: '', date: '' });
  });

  it('a new item starts Manual; inside a named milestone (the Gantt rule) Project milestone', () => {
    expect(emptyActionSourceForm().source).toBe(ActionSource.Manual);
    expect(emptyActionSourceForm(true).source).toBe(ActionSource.ProjectMilestone);
  });

  it('refuses a reference over 200 characters after trimming, with the server wording', () => {
    const form = { source: ActionSource.Meeting, reference: 'x'.repeat(200), date: '' };
    expect(actionSourceProblem(form, today)).toBeNull();
    expect(actionSourceProblem({ ...form, reference: `  ${'x'.repeat(200)}  ` }, today)).toBeNull();
    expect(actionSourceProblem({ ...form, reference: 'x'.repeat(201) }, today)).toBe(SOURCE_REFERENCE_TOO_LONG);
    expect(SOURCE_REFERENCE_TOO_LONG).toBe('Source reference must not exceed 200 characters.');
  });

  it('refuses a source date after today; today and earlier are fine', () => {
    const form = { source: ActionSource.Email, reference: '', date: today };
    expect(actionSourceProblem(form, today)).toBeNull();
    expect(actionSourceProblem({ ...form, date: '2026-01-01' }, today)).toBeNull();
    expect(actionSourceProblem({ ...form, date: '2026-12-09' }, today))
      .toBe('The source date cannot be after today (2026-12-08).');
    expect(sourceDateAfterTodayMessage(today)).toBe('The source date cannot be after today (2026-12-08).');
  });

  it('checks only a changed date, as the server does', () => {
    const form = { source: ActionSource.Email, reference: '', date: '2026-12-20' };
    expect(actionSourceProblem(form, today, '2026-12-20')).toBeNull();
    expect(actionSourceProblem(form, today, '2026-12-19')).not.toBeNull();
  });

  it('create sends only what differs from the defaults', () => {
    expect(actionSourceCreate(emptyActionSourceForm())).toEqual({});
    expect(actionSourceCreate({ source: ActionSource.Manual, reference: '   ', date: '' })).toEqual({});
    expect(actionSourceCreate({ source: ActionSource.Meeting, reference: ' MoM 03-Nov ', date: '2026-11-03' }))
      .toEqual({ source: ActionSource.Meeting, sourceReference: 'MoM 03-Nov', sourceDate: '2026-11-03' });
  });

  it('edit sends only what changed (as tagsPatch); blanks remove', () => {
    const original = { source: ActionSource.Meeting, reference: 'MoM 03-Nov', date: '2026-11-03' };
    expect(actionSourcePatch(original, { ...original })).toEqual({});
    expect(actionSourcePatch(original, { ...original, reference: ' MoM 03-Nov ' })).toEqual({}, 'trimmed = unchanged');
    expect(actionSourcePatch(original, { ...original, source: ActionSource.Email }))
      .toEqual({ source: ActionSource.Email });
    expect(actionSourcePatch(original, { ...original, reference: '' })).toEqual({ sourceReference: '' });
    expect(actionSourcePatch(original, { ...original, reference: 'E-mail 04-Nov' }))
      .toEqual({ sourceReference: 'E-mail 04-Nov' });
    expect(actionSourcePatch(original, { ...original, date: '2026-11-04' })).toEqual({ sourceDate: '2026-11-04' });
    expect(actionSourcePatch(original, { ...original, date: '' })).toEqual({ clearSourceDate: true });
    // Never both a date and the clear flag (the server refuses that pair).
    const p = actionSourcePatch(original, { ...original, date: '' });
    expect(p.sourceDate).toBeUndefined();
  });

  it('gives the two Excel cells', () => {
    expect(actionSourceCells({ source: 'email', sourceCode: ActionSource.Email, sourceLabel: 'E-mail',
      sourceReference: 'RE: budget' })).toEqual(['E-mail', 'RE: budget']);
    expect(actionSourceCells({ source: 'meeting' })).toEqual(['Meeting', '']);
    expect(actionSourceCells({})).toEqual(['Manual', '']);
  });
});
