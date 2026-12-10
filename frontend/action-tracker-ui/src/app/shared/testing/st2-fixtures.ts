// WO-2026-15 ST-2 responses for specs: workspaces with several linked strategies (an Approved one used by 2 projects,
// an Archived one used by 1, a Draft one used by none), the strategies list before and after a change, the plan
// picker's list, the objective options grouped by strategy, project responses whose objective belongs to an active or
// an archived strategy, and the refusals' bodies. Generated from the DTOs and serialised with the API's JSON options
// (enum names, null properties left out) by the mock-audit `apishape` tool (St2Fixtures.cs) — the archived flag, the
// link order and every refusal text come from the server's own WorkspaceStrategyRules. Do not edit
// api-fixtures-st2.json by hand; regenerate it.
import RAW from './api-fixtures-st2.json';
import { ProjectResponse, StrategicObjectiveOption } from '../../features/projects/models/project.models';
import { StrategicPlanDropdownItem, Workspace, WorkspaceStrategicPlan } from '../../features/workspaces/models/workspace.model';

/** A refusal as the route answers it: workspace routes `{ success: false, message }`, the project PUT a ProblemDetails. */
export interface St2Refusal {
  success?: boolean;
  message: string;
  title?: string;
  status?: number;
  detail?: string;
}

export interface St2Fixtures {
  workspaceId: string;
  /** canManageSettings; Digital Strategy (Approved, 2 projects), Research Plan (Archived, 1), Student Experience (Draft, 0). */
  workspaceManaged: Workspace;
  /** The same links; canManageSettings false. */
  workspaceReadOnly: Workspace;
  workspaceNoStrategies: Workspace;
  /** Only the archived Research Plan is linked. */
  workspaceArchivedOnly: Workspace;
  strategies: WorkspaceStrategicPlan[];
  /** After adding Campus Operations (Approved, linked last). */
  strategiesAfterAdd: WorkspaceStrategicPlan[];
  /** After removing Student Experience. */
  strategiesAfterRemove: WorkspaceStrategicPlan[];
  /** `GET /workspaces/strategic-plans`: the three linked plans, Campus Operations (Approved), Finance (Archived), Health Sciences (Pending Approval). */
  planOptions: StrategicPlanDropdownItem[];
  /** Digital Strategy's SO-001 and SO-002, then Student Experience's SO-001 — never the archived plan's. */
  objectiveOptions: StrategicObjectiveOption[];
  /** Strategic; objective SO-001 of Digital Strategy. */
  projectActiveObjective: ProjectResponse;
  /** Strategic; objective of the archived Research Plan (`strategicObjectivePlanArchived` true). */
  projectArchivedObjective: ProjectResponse;
  /** The archived objective, seen through a project role only (`canOpenWorkspace` false). */
  projectViaRole: ProjectResponse;
  projectOperational: ProjectResponse;
  refusals: {
    /** 409: Digital Strategy is used by 2 projects. */
    removeInUse: St2Refusal;
    /** 409: Finance Plan is archived. */
    addArchived: St2Refusal;
    /** 404: an unknown or deleted plan. */
    unknownPlan: St2Refusal;
    /** 409: two saves at once. */
    concurrent: St2Refusal;
    /** 400 from the project PUT: "This objective belongs to an archived strategy." */
    objectiveArchived: St2Refusal;
  };
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function st2(): St2Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as St2Fixtures;
}
