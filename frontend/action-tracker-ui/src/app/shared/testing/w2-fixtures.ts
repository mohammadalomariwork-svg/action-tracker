// WO-2026-12 W-2 responses for specs: the department view widgets' data for one small office (Digital Services, Finance
// and "Other"), the flags and the chart's months worked out by the server's own rules (DepartmentViewRules). Generated
// from the DTOs and serialised with the API's JSON options (null properties left out) by the mock-audit `apishape` tool
// (W2Fixtures.cs) — the JSON the API really sends. Do not edit api-fixtures-w2.json by hand; regenerate it.
import RAW from './api-fixtures-w2.json';
import {
  OfficeActionsListData, BaselineForecastData, ProjectTableData,
} from '../../models/department-view-widget.model';

export interface W2Fixtures {
  /** The day the figures are for (yyyy-MM-dd). */
  asOf: string;
  /** Four projects with a RAG, worst first (Red, Amber, Green, Green without a baseline), 3 a page, the default columns. */
  table: ProjectTableData;
  /** Every column, sorted by name, with the Draft project (no RAG). */
  tableAllColumns: ProjectTableData;
  /** ChooseWorkspace: no rows, the sentence only. */
  tableChoose: ProjectTableData;
  /** 4 of 5 projects over Nov 2026 – Jul 2027: two past their baseline, one on it, one without a baseline. */
  chart: BaselineForecastData;
  /** One project whose bars all end before the months drawn. */
  chartOutside: BaselineForecastData;
  /** No project under way. */
  chartNone: BaselineForecastData;
  /** 3 of 6 open office actions (2 overdue): 9 days overdue (owner +2), 3 days overdue, due in 4 days unassigned. */
  officeList: OfficeActionsListData;
  /** No open office action. */
  officeListEmpty: OfficeActionsListData;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function w2(): W2Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as W2Fixtures;
}
