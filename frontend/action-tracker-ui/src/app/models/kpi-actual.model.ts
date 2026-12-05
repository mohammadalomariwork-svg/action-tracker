/**
 * CR-001-F — KPI Actuals models for the period grid + approval workflow.
 *
 * The actual itself is the workflow record — Status / Submitted* / Reviewed*
 * fields all live on the entity. There is no separate "request" table.
 */

// The API writes these enums as camelCase names.
export type KpiActualStatus = 'draft' | 'pendingApproval' | 'approved' | 'rejected';
export type KpiActualPeriodType = 'quarter' | 'semiAnnual' | 'annual';
export type KpiDirection = 'higherIsBetter' | 'lowerIsBetter' | 'onTarget';

/** `GET /kpi-actuals/history` takes the period type as a number. */
export const KPI_ACTUAL_PERIOD_TYPE: Record<KpiActualPeriodType, number> = {
  quarter: 0,
  semiAnnual: 1,
  annual: 2,
};

export interface KpiActual {
  id: string;
  kpiTargetId: string;
  kpiId: string;
  kpiName: string;
  strategicObjectiveId: string;
  orgUnitId: string;
  orgUnitName: string;

  periodType: KpiActualPeriodType;
  periodTypeName: string;
  periodIndex: number;
  year: number;
  periodLabel: string;

  actualValue: number;
  targetValue?: number | null;
  direction: KpiDirection;
  directionName: string;
  achievementPercent?: number | null;

  notes?: string | null;

  status: KpiActualStatus;
  statusName: string;

  submittedByUserId?: string | null;
  submittedByDisplayName?: string | null;
  submittedAtUtc?: string | null;
  assignedReviewerUserId?: string | null;
  assignedReviewerDisplayName?: string | null;
  reviewedByUserId?: string | null;
  reviewedByDisplayName?: string | null;
  reviewedAtUtc?: string | null;
  reviewerComment?: string | null;

  createdAtUtc: string;
  modifiedAtUtc?: string | null;

  documentCount: number;
}

export interface KpiActualGridRow {
  periodType: KpiActualPeriodType;
  periodIndex: number;
  year: number;
  periodLabel: string;
  targetValue?: number | null;
  direction: KpiDirection;
  current?: KpiActual | null;
  periodEndUtc: string;
  periodHasEnded: boolean;
}

export interface KpiActualGridResponse {
  kpiId: string;
  kpiTargetId: string;
  kpiName: string;
  periodType: KpiActualPeriodType;
  periodTypeName: string;
  year: number;
  rows: KpiActualGridRow[];
}

export interface CreateKpiActualRequest {
  kpiTargetId: string;
  periodType: KpiActualPeriodType;
  periodIndex: number;
  year: number;
  actualValue: number;
  notes?: string | null;
}

export interface UpdateKpiActualRequest {
  actualValue: number;
  notes?: string | null;
}

export interface SubmitKpiActualRequest {
  actualId: string;
}

export interface ReviewKpiActualRequest {
  actualId: string;
  isApproved: boolean;
  reviewComment?: string | null;
}

export interface KpiActualSummary {
  pendingKpiActuals: number;
}

export const KPI_ACTUAL_STATUS_CONFIG: Record<KpiActualStatus, { label: string; cssClass: string }> = {
  draft:           { label: 'Draft',            cssClass: 'bg-secondary text-white' },
  pendingApproval: { label: 'Pending Approval', cssClass: 'bg-warning text-dark' },
  approved:        { label: 'Approved',         cssClass: 'bg-success text-white' },
  rejected:        { label: 'Rejected',         cssClass: 'bg-danger text-white' },
};
