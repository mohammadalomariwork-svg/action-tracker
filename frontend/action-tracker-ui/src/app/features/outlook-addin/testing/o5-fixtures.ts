// WO-2026-13 O-5 responses for the convert forms' specs: the O-1 targets (workspaces, projects, milestones, assignees),
// the O-2 conversion answers (created, files partly attached, in a project, a project), the links read after a lost
// answer, two refusals, and the web routes the forms reuse (calendar, Project Managers list, objectives,
// classifications, people lookup). Generated from the DTOs with the API's JSON options by the scratch `apishape-o5`
// tool — the JSON the API really sends; refusal texts come from the classes that throw them. Do not edit
// api-fixtures-o5.json by hand; regenerate it.
import RAW from './api-fixtures-o5.json';
import { ApiResponse } from '../../../core/models/api-response.model';
import { ProjectClassification } from '../../../models/project-classification.model';
import { WorkspaceCalendar } from '../../../models/work-calendar.model';
import { StrategicObjectiveOption } from '../../projects/models/project.models';
import { WorkspaceProjectManager } from '../../workspaces/models/workspace.model';
import {
  AssigneeTargets, EmailActionItemResult, EmailLinkRecord, EmailProjectResult, ProjectTargetMilestones, ProjectTargetPage,
  WorkspaceTarget,
} from '../models/outlook-addin.models';

export interface O5Fixtures {
  /** Digital Services and Library Office (private). */
  workspacesItem: ApiResponse<WorkspaceTarget[]>;
  workspacesItemOne: ApiResponse<WorkspaceTarget[]>;
  workspacesNone: ApiResponse<WorkspaceTarget[]>;
  /** Both on the PM list; only Digital Services can take a strategic project. */
  workspacesProject: ApiResponse<WorkspaceTarget[]>;
  /** Page 1 of 2 (page size 2, total 3): PRJ-2026-021 (Active, workspace open) and PRJ-2026-027 (Draft, project role only). */
  projectsPage1: ApiResponse<ProjectTargetPage>;
  projectsPage2: ApiResponse<ProjectTargetPage>;
  projectsNone: ApiResponse<ProjectTargetPage>;
  /** PRJ-2026-021 (1 Dec 2026 – 30 Jun 2027): General + Design (4 Jan – 26 Feb 2027). */
  milestones: ApiResponse<ProjectTargetMilestones>;
  /** PRJ-2026-027: no General milestone yet, one named milestone. */
  milestonesNoGeneral: ApiResponse<ProjectTargetMilestones>;
  projectNotATarget: ApiResponse<unknown>;
  /** Pool Hessa, Mariam (the user), Omar, Sara; the sample's addresses: three assignable, library.office not. */
  assignees: ApiResponse<AssigneeTargets>;
  /** A project's pool: Mariam and Omar; Sara is not assignable there. */
  assigneesProject: ApiResponse<AssigneeTargets>;
  /** KU Standard, Monday–Friday, 2 and 3 December 2026 off; window 2026-06-01 … 2027-12-31. */
  calendar: ApiResponse<WorkspaceCalendar>;
  /** Omar and the user (u-pane). */
  projectManagers: ApiResponse<WorkspaceProjectManager[]>;
  projectManagersWithoutMe: ApiResponse<WorkspaceProjectManager[]>;
  objectives: ApiResponse<StrategicObjectiveOption[]>;
  classifications: ApiResponse<ProjectClassification[]>;
  peopleLookup: ApiResponse<{ id: string; displayName: string; email?: string; orgUnitName?: string }[]>;
  /** ACT-160, standalone, two files attached. */
  itemCreated: ApiResponse<EmailActionItemResult>;
  /** ACT-161: one file attached, one skipped with the server's reason; description and e-mail text cut. */
  itemPartial: ApiResponse<EmailActionItemResult>;
  /** ACT-162 in PRJ-2026-021, milestone Design. */
  itemInProject: ApiResponse<EmailActionItemResult>;
  /** PRJ-2026-040, Draft. */
  projectCreated: ApiResponse<EmailProjectResult>;
  /** The links after ACT-160 was saved. */
  linksAfterItem: ApiResponse<EmailLinkRecord[]>;
  /** The links after PRJ-2026-040 was saved. */
  linksAfterProject: ApiResponse<EmailLinkRecord[]>;
  /** 400: Planned end 2026-12-02 is not a working day. */
  refusalNonWorking: ApiResponse<unknown>;
  /** 503: tags are switched off. */
  refusalTagsUnavailable: ApiResponse<unknown>;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function o5(): O5Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as O5Fixtures;
}
