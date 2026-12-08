import {
  DECISION_OWNER_REQUIRED, DECISION_TEXT_REQUIRED, DECISION_TITLE_REQUIRED, EMPTY_DECISION_FORM,
  daysPendingLabel, decideProblem, decisionProblems, decisionTooLongMessage, toDecisionInput,
} from './project-decision-rules.util';

// WO-2026-12 F-3: the client copy of ProjectDecisionFieldRules — same limits, wording and order
// as the server (ProjectDecisionServiceTests.The_field_rules_hold_and_texts_are_stored_trimmed).
describe('project-decision-rules.util (WO-2026-12 F-3)', () => {
  const ok = { ...EMPTY_DECISION_FORM, title: 'Choose the vendor', decisionOwnerUserId: 'u-1' };

  it('accepts a title and an owner', () => {
    expect(decisionProblems(ok)).toEqual([]);
  });

  it('needs a title and an owner, after trimming', () => {
    expect(decisionProblems({ ...EMPTY_DECISION_FORM, title: '   ', decisionOwnerUserId: ' ' }))
      .toEqual([DECISION_TITLE_REQUIRED, DECISION_OWNER_REQUIRED]);
  });

  it('applies the lengths after trimming, in the server order', () => {
    expect(decisionProblems({ ...ok, title: '  ' + 't'.repeat(255) + '  ' })).toEqual([]);
    expect(decisionProblems({
      ...ok, title: 't'.repeat(256), description: 'd'.repeat(4001), impactIfLate: 'i'.repeat(501), decisionOwnerUserId: '',
    })).toEqual([
      'Title must not exceed 255 characters.',
      'Description must not exceed 4,000 characters.',
      'Impact if late must not exceed 500 characters.',
      DECISION_OWNER_REQUIRED,
    ]);
    expect(decisionProblems({ ...ok, description: 'd'.repeat(4000), impactIfLate: 'i'.repeat(500) })).toEqual([]);
  });

  it('words a length like the server (N0)', () => {
    expect(decisionTooLongMessage('Decision', 4000)).toBe('Decision must not exceed 4,000 characters.');
  });

  it('needs a decision text of at most 4,000 characters to decide', () => {
    expect(decideProblem('  ')).toBe(DECISION_TEXT_REQUIRED);
    expect(decideProblem(null)).toBe(DECISION_TEXT_REQUIRED);
    expect(decideProblem('x'.repeat(4001))).toBe('Decision must not exceed 4,000 characters.');
    expect(decideProblem(' ' + 'x'.repeat(4000) + ' ')).toBeNull();
  });

  it('sends trimmed texts and empty optional values as null', () => {
    expect(toDecisionInput({
      title: '  Pick  ', description: '   ', impactIfLate: ' late ', neededByDate: '', milestoneId: '', decisionOwnerUserId: ' u-1 ',
    })).toEqual({
      title: 'Pick', description: null, impactIfLate: 'late', neededByDate: null, milestoneId: null, decisionOwnerUserId: 'u-1',
    });
    expect(toDecisionInput({ ...ok, neededByDate: '2030-06-03', milestoneId: 'm-1' }).neededByDate).toBe('2030-06-03');
  });

  it('labels the days pending', () => {
    expect(daysPendingLabel(null)).toBeNull();
    expect(daysPendingLabel(0)).toBe('raised today');
    expect(daysPendingLabel(1)).toBe('1 day');
    expect(daysPendingLabel(11)).toBe('11 days');
  });
});
