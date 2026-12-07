/**
 * WO-2026-12 F-1: what a register row is — a Risk (may happen) or an Issue (has happened).
 * The API sends the C# name, as it does for `status` and `riskRating`; rows from before F-1 are Risks.
 */
export type RiskKind = 'Risk' | 'Issue';

export const RISK_KINDS: readonly RiskKind[] = ['Risk', 'Issue'];

export interface ProjectRisk {
  id: string;
  riskCode: string;
  projectId: string;
  projectName: string;
  title: string;
  description: string;
  category: string;
  probabilityScore: number;
  impactScore: number;
  riskScore: number;
  riskRating: string; // Critical, High, Medium, Low
  status: string; // Open, Mitigating, Accepted, Transferred, Closed
  /** F-1: Risk or Issue. */
  kind: RiskKind;
  mitigationPlan?: string;
  contingencyPlan?: string;
  riskOwnerUserId?: string;
  riskOwnerDisplayName?: string;
  identifiedDate: string;
  dueDate?: string;
  closedDate?: string;
  notes?: string;
  createdByUserId?: string;
  createdByDisplayName?: string;
  createdAt: string;
  updatedAt: string;
}

export interface ProjectRiskSummary {
  id: string;
  riskCode: string;
  title: string;
  category: string;
  riskScore: number;
  riskRating: string;
  status: string;
  /** F-1: Risk or Issue. */
  kind: RiskKind;
  riskOwnerDisplayName?: string;
  identifiedDate: string;
  dueDate?: string;
}

export interface CreateProjectRisk {
  projectId: string;
  title: string;
  description: string;
  category: string;
  probabilityScore: number;
  impactScore: number;
  status?: string;
  /** F-1: missing = Risk. */
  kind?: RiskKind;
  mitigationPlan?: string;
  contingencyPlan?: string;
  riskOwnerUserId?: string;
  dueDate?: string;
  notes?: string;
}

export interface UpdateProjectRisk {
  title: string;
  description: string;
  category: string;
  probabilityScore: number;
  impactScore: number;
  status: string;
  /** F-1: missing = keep the stored kind. */
  kind?: RiskKind;
  mitigationPlan?: string;
  contingencyPlan?: string;
  riskOwnerUserId?: string;
  dueDate?: string;
  closedDate?: string;
  notes?: string;
}

export interface ProjectRiskStats {
  totalRisks: number;
  openRisks: number;
  criticalCount: number;
  highCount: number;
  mediumCount: number;
  lowCount: number;
  closedCount: number;
  overdueCount: number;
  /** F-1: live rows of kind Risk; `totalRisks` = `riskCount` + `issueCount`. */
  riskCount: number;
  /** F-1: live rows of kind Issue. */
  issueCount: number;
}

export const RISK_CATEGORIES: string[] = [
  'Technical', 'Schedule', 'Resource', 'Budget', 'External', 'Quality', 'Scope', 'Compliance'
];

export const RISK_STATUSES: string[] = [
  'Open', 'Mitigating', 'Accepted', 'Transferred', 'Closed'
];
