import {
  STATUS_UPDATE_DATE_REQUIRED_MESSAGE, STATUS_UPDATE_EMPTY_MESSAGE, STATUS_UPDATE_FIELDS, daysAgoLabel,
  statusUpdateProblems, statusUpdateTooLongMessage, toStatusUpdateInput,
} from './project-status-update-rules.util';
import { ProjectStatusUpdateInput } from '../../models/project-status-update.model';

const input = (over: Partial<ProjectStatusUpdateInput> = {}): ProjectStatusUpdateInput => ({
  reportDate: '2026-12-07', done: null, next: null, blockers: null, headlineIssue: null, askOfSponsor: null, ...over,
});

// WO-2026-12 F-2: client copy of ProjectStatusUpdateFieldRules + the service's report-date check.
describe('project-status-update-rules.util (WO-2026-12 F-2)', () => {
  it('uses the server\'s limits and wording', () => {
    expect(STATUS_UPDATE_FIELDS.map(f => [f.key, f.label, f.max])).toEqual([
      ['done', 'Done', 4000], ['next', 'Next', 4000], ['blockers', 'Blockers', 4000],
      ['headlineIssue', 'Headline issue', 200], ['askOfSponsor', 'Ask of the sponsor', 200],
    ]);
    expect(STATUS_UPDATE_EMPTY_MESSAGE).toBe(
      'A status update needs text in at least one of Done, Next, Blockers, Headline issue or Ask of the sponsor.');
    expect(statusUpdateTooLongMessage('Done', 4000)).toBe('Done must not exceed 4,000 characters.');
    expect(statusUpdateTooLongMessage('Headline issue', 200)).toBe('Headline issue must not exceed 200 characters.');
  });

  it('needs text in at least one field — whitespace does not count', () => {
    expect(statusUpdateProblems(input(), '2026-12-07')).toEqual([STATUS_UPDATE_EMPTY_MESSAGE]);
    expect(statusUpdateProblems(input({ done: '   \n ' }), '2026-12-07')).toEqual([STATUS_UPDATE_EMPTY_MESSAGE]);
    for (const f of STATUS_UPDATE_FIELDS) {
      expect(statusUpdateProblems(input({ [f.key]: 'x' }), '2026-12-07')).withContext(f.key).toEqual([]);
    }
  });

  it('counts the trimmed length, at the limit and one over', () => {
    expect(statusUpdateProblems(input({ done: 'a'.repeat(4000) }), '2026-12-07')).toEqual([]);
    expect(statusUpdateProblems(input({ done: '  ' + 'a'.repeat(4000) + '  ' }), '2026-12-07')).toEqual([]);
    expect(statusUpdateProblems(input({ done: 'a'.repeat(4001) }), '2026-12-07'))
      .toEqual(['Done must not exceed 4,000 characters.']);
    expect(statusUpdateProblems(input({ headlineIssue: 'a'.repeat(200) }), '2026-12-07')).toEqual([]);
    expect(statusUpdateProblems(input({ headlineIssue: 'a'.repeat(201) }), '2026-12-07'))
      .toEqual(['Headline issue must not exceed 200 characters.']);
    expect(statusUpdateProblems(input({ done: 'x', askOfSponsor: 'a'.repeat(201) }), '2026-12-07'))
      .toEqual(['Ask of the sponsor must not exceed 200 characters.']);
  });

  it('refuses a report date after today and a missing one; today itself is fine', () => {
    expect(statusUpdateProblems(input({ done: 'x', reportDate: '2026-12-07' }), '2026-12-07')).toEqual([]);
    expect(statusUpdateProblems(input({ done: 'x', reportDate: '2026-11-01' }), '2026-12-07')).toEqual([]);
    expect(statusUpdateProblems(input({ done: 'x', reportDate: '2026-12-08' }), '2026-12-07'))
      .toEqual(['The report date cannot be after today (2026-12-07).']);
    expect(statusUpdateProblems(input({ done: 'x', reportDate: '' }), '2026-12-07')).toEqual([STATUS_UPDATE_DATE_REQUIRED_MESSAGE]);
  });

  it('sends trimmed texts and empty ones as null', () => {
    expect(toStatusUpdateInput('2026-12-07', { done: ' a ', next: '', blockers: '  ', headlineIssue: 'h', askOfSponsor: '' }))
      .toEqual({ reportDate: '2026-12-07', done: 'a', next: null, blockers: null, headlineIssue: 'h', askOfSponsor: null });
  });

  it('words the days since the last update', () => {
    expect(daysAgoLabel(null)).toBeNull();
    expect(daysAgoLabel(undefined)).toBeNull();
    expect(daysAgoLabel(0)).toBe('today');
    expect(daysAgoLabel(1)).toBe('yesterday');
    expect(daysAgoLabel(18)).toBe('18 days ago');
  });
});
