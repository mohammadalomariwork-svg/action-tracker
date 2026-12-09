// WO-2026-12 W-1 responses for specs: the six portfolio overview widgets' data for one small office (Digital Services,
// Finance and "Other"; four projects, four milestones), the "vs plan" figures worked out by the server's own rule
// (PortfolioWidgetRules.DoneVsPlan — Actions done against the planned %, AM-11). Generated from the DTOs and
// serialised with the API's JSON options (null properties left out) by the mock-audit `apishape` tool (W1Fixtures.cs)
// — the JSON the API really sends. Do not edit api-fixtures-w1.json by hand; regenerate it.
import RAW from './api-fixtures-w1.json';
import {
  OfficeActionsByDepartmentData, PortfolioAttentionData, PortfolioDepartmentHealthData, PortfolioStatsData,
  PortfolioTypeSplitData, PortfolioUpcomingGatesData,
} from '../../models/portfolio-widget.model';

export interface W1Fixtures {
  /** The day the figures are for (yyyy-MM-dd). */
  asOf: string;
  /** Every tile: 4 projects (2 strategic, 2 operational; 2 green, 1 amber, 1 red), Actions done 46.7 vs plan 55. */
  stats: PortfolioStatsData;
  /** ChooseWorkspace: no figures, the sentence only. */
  statsChoose: PortfolioStatsData;
  /** Digital Services (red + amber, Worse), Finance (green, Same), Other (green, no baseline, no trend yet). */
  departmentHealth: PortfolioDepartmentHealthData;
  /** The red project (issue from its update, ask a decision) and the amber one (issue a risk, ask from its update, stale). */
  attention: PortfolioAttentionData;
  /** Red only, none red. */
  attentionRedOnly: PortfolioAttentionData;
  /** Three departments and the total (6 open, 2 overdue, 1 due this week, 5 of 7 on time); ageing 2 / 2 / 1 / 1. */
  officeActions: OfficeActionsByDepartmentData;
  /** An office without an org unit: one row, the "no org unit" sentence, no ageing. */
  officeNoOrgUnit: OfficeActionsByDepartmentData;
  /** Strategic (2 projects) and Operational (2, one without a baseline). */
  typeSplit: PortfolioTypeSplitData;
  /** The overdue gate first, then a key milestone and a gate; 3 in all. */
  gates: PortfolioUpcomingGatesData;
  /** Nothing in the next 14 days. */
  gatesNone: PortfolioUpcomingGatesData;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function w1(): W1Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as W1Fixtures;
}
