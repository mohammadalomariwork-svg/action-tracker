import {
  RISK_DUE_DATE_PAST_MESSAGE, closedDateToKeep, firstAcceptedNewRiskDueDate, newRiskDueDateProblem,
} from './risk-form.util';

describe('risk-form.util (WO-2026-11 P-5)', () => {
  describe('due date of a new risk (CreateProjectRiskDtoValidator: DueDate > UtcNow)', () => {
    it('accepts from the UTC day after now', () => {
      // 10:00 in Dubai = 06:00 UTC on 2 Dec: midnight of 2 Dec is past, 3 Dec is not.
      const now = new Date('2026-12-02T06:00:00Z');
      expect(firstAcceptedNewRiskDueDate(now)).toBe('2026-12-03');
      expect(newRiskDueDateProblem('2026-12-02', now)).toBe(RISK_DUE_DATE_PAST_MESSAGE);
      expect(newRiskDueDateProblem('2026-11-30', now)).toBe(RISK_DUE_DATE_PAST_MESSAGE);
      expect(newRiskDueDateProblem('2026-12-03', now)).toBeNull();
    });

    it('follows the UTC day, not the browser day (01:00 in Dubai is still the day before in UTC)', () => {
      const now = new Date('2026-12-01T21:00:00Z');   // 2 Dec 01:00 in Dubai
      expect(firstAcceptedNewRiskDueDate(now)).toBe('2026-12-02');
      expect(newRiskDueDateProblem('2026-12-02', now)).toBeNull();   // the server accepts it
      expect(newRiskDueDateProblem('2026-12-01', now)).toBe(RISK_DUE_DATE_PAST_MESSAGE);
    });

    it('crosses month and year ends', () => {
      expect(firstAcceptedNewRiskDueDate(new Date('2026-12-31T23:59:59Z'))).toBe('2027-01-01');
      expect(firstAcceptedNewRiskDueDate(new Date('2028-02-28T12:00:00Z'))).toBe('2028-02-29');
    });

    it('has nothing to say without a date', () => {
      expect(newRiskDueDateProblem('', new Date())).toBeNull();
      expect(newRiskDueDateProblem(null, new Date())).toBeNull();
      expect(newRiskDueDateProblem(undefined, new Date())).toBeNull();
    });
  });

  describe('closed date on an edit (ProjectRiskService.UpdateAsync copies the request value)', () => {
    const closed = { status: 'Closed', closedDate: '2026-11-20T10:15:30.123Z' };

    it('sends the stored closed date back while the risk stays Closed', () => {
      expect(closedDateToKeep(closed, 'Closed')).toBe('2026-11-20T10:15:30.123Z');
    });

    it('sends nothing when the status changes (the server sets or clears it)', () => {
      expect(closedDateToKeep(closed, 'Open')).toBeUndefined();
      expect(closedDateToKeep({ status: 'Open', closedDate: null }, 'Closed')).toBeUndefined();
      expect(closedDateToKeep({ status: 'Mitigating' }, 'Mitigating')).toBeUndefined();
    });

    it('sends nothing for a Closed risk without a stored date, or no risk', () => {
      expect(closedDateToKeep({ status: 'Closed', closedDate: null }, 'Closed')).toBeUndefined();
      expect(closedDateToKeep(null, 'Closed')).toBeUndefined();
    });
  });
});
