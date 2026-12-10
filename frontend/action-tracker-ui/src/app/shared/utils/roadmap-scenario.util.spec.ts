import { placeScenarioDate, scenarioWorkingDays } from './roadmap-scenario.util';
import { dayOfWeekOf } from './work-calendar.util';

/**
 * WO-2026-12 W-7: the client copy of RoadmapScenarioRules.Place / SignedWorkingDays — the same cases as the server's
 * RoadmapScenarioTests (Rules_*), on a Monday–Friday week with a holiday.
 */
describe('roadmap-scenario.util (W-7, client copy of RoadmapScenarioRules)', () => {
  const holiday = '2031-03-19';   // a Wednesday
  const works = (day: string) => day !== holiday && dayOfWeekOf(day) !== 0 && dayOfWeekOf(day) !== 6;

  describe('placeScenarioDate', () => {
    it('keeps a working day inside the bounds', () => {
      expect(placeScenarioDate('2031-03-18', '2031-01-01', '2031-12-31', works)).toBe('2031-03-18');
    });

    it('takes the nearest working day on or before a day off: a Saturday its Friday, a holiday the day before', () => {
      expect(placeScenarioDate('2031-03-15', '2031-01-01', '2031-12-31', works)).toBe('2031-03-14');
      expect(placeScenarioDate(holiday, '2031-01-01', '2031-12-31', works)).toBe('2031-03-18');
    });

    it('takes the nearest after when none lies on or before it inside the bounds', () => {
      expect(placeScenarioDate('2031-03-15', '2031-03-15', '2031-12-31', works)).toBe('2031-03-17');
    });

    it('keeps the day within the bounds: below the lowest, above the highest', () => {
      expect(placeScenarioDate('2030-06-01', '2031-02-03', '2031-12-31', works)).toBe('2031-02-03');
      expect(placeScenarioDate('2032-06-01', '2031-01-01', '2031-08-31', works)).toBe('2031-08-29');   // Sunday 31 → Friday 29
    });

    it('is null when the bounds hold no working day, or are the wrong way round', () => {
      expect(placeScenarioDate('2031-03-15', '2031-03-15', '2031-03-16', works)).toBeNull();
      expect(placeScenarioDate('2031-03-18', '2031-03-20', '2031-03-10', works)).toBeNull();
    });
  });

  describe('scenarioWorkingDays', () => {
    it('counts the working days after `from` up to `to`, forwards and backwards, the holiday left out', () => {
      expect(scenarioWorkingDays(works, '2031-03-17', '2031-03-17')).toBe(0);
      expect(scenarioWorkingDays(works, '2031-03-17', '2031-03-21')).toBe(3);    // Tue, Thu, Fri (Wed is the holiday)
      expect(scenarioWorkingDays(works, '2031-03-21', '2031-03-17')).toBe(-3);   // Mon, Tue, Thu
      expect(scenarioWorkingDays(works, '2031-03-14', '2031-03-17')).toBe(1);    // over a weekend
    });
  });
});
