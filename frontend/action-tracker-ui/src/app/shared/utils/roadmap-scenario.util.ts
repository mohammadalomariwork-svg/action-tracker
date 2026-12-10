import { addDays } from './work-calendar.util';

// WO-2026-12 W-7: the client copy of RoadmapScenarioRules.Place and RoadmapScenarioRules.SignedWorkingDays
// (backend Features/Dashboard/RoadmapScenarioRules.cs) — change both together. The roadmap's scenario mode places a dragged
// or keyed date with them before it asks the server, so what the user sees while moving is where the server puts it.
// Days are `yyyy-MM-dd`.

/**
 * Where a move lands: the day asked, kept within `lowest` … `highest`, on a working day — the nearest one on or before it,
 * else the nearest after it. Null when the bounds hold no working day (the server ignores such a move).
 */
export function placeScenarioDate(
  requested: string, lowest: string, highest: string, isWorkingDay: (day: string) => boolean,
): string | null {
  if (lowest > highest) return null;
  const day = requested < lowest ? lowest : requested > highest ? highest : requested;
  for (let d = day; d >= lowest; d = addDays(d, -1)) {
    if (isWorkingDay(d)) return d;
  }
  for (let d = addDays(day, 1); d <= highest; d = addDays(d, 1)) {
    if (isWorkingDay(d)) return d;
  }
  return null;
}

/**
 * The working days that take `from` to `to` (negative backwards, 0 for the same day): the working days after `from` up to
 * `to` — what a milestone's start moves by when its due day moves.
 */
export function scenarioWorkingDays(isWorkingDay: (day: string) => boolean, from: string, to: string): number {
  let count = 0;
  if (to > from) {
    for (let d = addDays(from, 1); d <= to; d = addDays(d, 1)) {
      if (isWorkingDay(d)) count++;
    }
    return count;
  }
  for (let d = to; d < from; d = addDays(d, 1)) {
    if (isWorkingDay(d)) count++;
  }
  return -count;
}
