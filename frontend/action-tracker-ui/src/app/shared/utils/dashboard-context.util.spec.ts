import {
  MAX_PERIOD_YEARS, dayWords, parseDepartment, parseId, parsePeriod, parseProjectType, parseRag, parseYear, periodLabel,
  periodRange, rangePeriod,
} from './dashboard-context.util';

// The client copy of DashboardContextRules (DashboardRules.cs): each case is one of DashboardContextRulesTests.
describe('dashboard-context.util (WO-2026-12 F-8, client copy of DashboardContextRules)', () => {
  describe('the period', () => {
    it('none is none (the server takes this quarter)', () => {
      expect(parsePeriod(null)).toEqual({ value: null, problem: null });
      expect(parsePeriod('  ')).toEqual({ value: null, problem: null });
    });

    it('a named period in any case, trimmed, as the rules write it', () => {
      expect(parsePeriod('thisMonth').value).toBe('thisMonth');
      expect(parsePeriod(' THISQUARTER ').value).toBe('thisQuarter');
      expect(parsePeriod('thisyear').value).toBe('thisYear');
    });

    it('a range of days, both inclusive, written back the same way', () => {
      expect(parsePeriod('2026-01-01..2026-03-31').value).toBe('2026-01-01..2026-03-31');
      expect(parsePeriod(' 2026-05-05..2026-05-05 ').value).withContext('one day').toBe('2026-05-05..2026-05-05');
    });

    it('a range that ends before it starts is refused with the server\'s reason', () => {
      expect(parsePeriod('2026-03-02..2026-03-01').problem).toBe('A period cannot end before it starts.');
    });

    it('at most three years: the day before the same date three years on is the last one', () => {
      expect(MAX_PERIOD_YEARS).toBe(3);
      expect(parsePeriod('2026-01-01..2028-12-31').problem).toBeNull();
      expect(parsePeriod('2026-01-01..2029-01-01').problem).toBe('A period can be at most 3 years long.');
    });

    it('29 February counts three years to 28 February (DateOnly.AddYears)', () => {
      expect(parsePeriod('2024-02-29..2027-02-27').problem).toBeNull();
      expect(parsePeriod('2024-02-29..2027-02-28').problem).toBe('A period can be at most 3 years long.');
    });

    it('anything else is not a period, named in the reason', () => {
      const reason = (v: string) => `"${v}" is not a period. Use thisMonth, thisQuarter, thisYear or a range of days yyyy-MM-dd..yyyy-MM-dd.`;
      for (const value of ['lastYear', '2026-01-01', '2026-01-01..', '2026-1-01..2026-02-01', '2026-02-30..2026-03-01',
        '2026-01-01..2026-02-01..2026-03-01', '2026-13-01..2026-12-01', '01/01/2026..02/01/2026']) {
        expect(parsePeriod(value)).withContext(value).toEqual({ value: null, problem: reason(value) });
      }
    });

    it('a leap day only in a leap year', () => {
      expect(parsePeriod('2028-02-29..2028-03-01').problem).toBeNull();
      expect(parsePeriod('2027-02-29..2027-03-01').problem).toContain('is not a period');
      expect(parsePeriod('2100-02-29..2100-03-01').problem).withContext('not every fourth year').toContain('is not a period');
      expect(parsePeriod('2000-02-29..2000-03-01').problem).withContext('every 400th year').toBeNull();
    });

    it('the filter bar\'s two days: both needed, then the same rules', () => {
      expect(rangePeriod('', '2026-01-01').problem).toBe('Choose the first and the last day of the period.');
      expect(rangePeriod('2026-02-01', '2026-01-01').problem).toBe('A period cannot end before it starts.');
      expect(rangePeriod('2026-01-01', '2029-01-01').problem).toBe('A period can be at most 3 years long.');
      expect(rangePeriod('2026-01-01', '2026-01-31')).toEqual({ value: '2026-01-01..2026-01-31', problem: null });
    });

    it('a range\'s days, and none for a named period', () => {
      expect(periodRange('2026-01-01..2026-01-31')).toEqual({ from: '2026-01-01', to: '2026-01-31' });
      expect(periodRange('thisYear')).toBeNull();
      expect(periodRange(undefined)).toBeNull();
    });

    it('in words', () => {
      expect(periodLabel(undefined)).toBe('This quarter');
      expect(periodLabel('thisMonth')).toBe('This month');
      expect(periodLabel('2026-01-01..2026-03-31')).toBe('1 Jan 2026 – 31 Mar 2026');
      expect(dayWords('2026-12-09')).toBe('9 Dec 2026');
    });
  });

  describe('the department', () => {
    it('none, "other" in any case, or a unit id (lower case)', () => {
      expect(parseDepartment('')).toEqual({ value: null, problem: null });
      expect(parseDepartment(' Other ').value).toBe('other');
      expect(parseDepartment('F8000000-0000-4000-8000-0000000000A1').value).toBe('f8000000-0000-4000-8000-0000000000a1');
    });

    it('anything else is refused with the server\'s reason', () => {
      expect(parseDepartment('finance').problem).toBe('"finance" is not a department. Use a department\'s id or "other".');
    });
  });

  describe('type and RAG', () => {
    it('one value each, any case, written as the API writes it', () => {
      expect(parseProjectType('strategic').value).toBe('Strategic');
      expect(parseProjectType(' OPERATIONAL ').value).toBe('Operational');
      expect(parseRag('amber').value).toBe('Amber');
      expect(parseRag('RED').value).toBe('Red');
      expect(parseRag(null).value).toBeNull();
    });

    it('anything else is refused with the server\'s reason', () => {
      expect(parseProjectType('both').problem).toBe('"both" is not a project type. Use Operational or Strategic.');
      expect(parseRag('Blue').problem).toBe('"Blue" is not a RAG. Use Red, Amber, Green.');
      expect(parseRag('Red,Amber').problem).withContext('one value only').toContain('is not a RAG');
    });
  });

  describe('ids and the year', () => {
    it('an id is a GUID in lower case, else named', () => {
      expect(parseId('F8000000-0000-4000-8000-000000000001', 'workspace').value).toBe('f8000000-0000-4000-8000-000000000001');
      expect(parseId('B', 'workspace').problem).toBe('"B" is not a workspace.');
      expect(parseId(undefined, 'project')).toEqual({ value: null, problem: null });
    });

    it('a year the dashboard offers', () => {
      expect(parseYear('2026', [2025, 2026]).value).toBe('2026');
      expect(parseYear('1999', [2025, 2026]).problem).toBe('"1999" is not a year this dashboard offers.');
      expect(parseYear('2026.5', [2026]).problem).toContain('is not a year');
    });
  });
});
