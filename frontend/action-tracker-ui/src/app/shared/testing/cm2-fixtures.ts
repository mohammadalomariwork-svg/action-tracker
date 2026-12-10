// WO-2026-15 CM-2 responses for specs: the committee inbox as My Actions and the action item page read it — the count
// (none, 3, 7, 23, unreadable), pages of open rows (an English row with markup and line breaks, an Arabic row with no
// due date and a meeting after today, a row whose text is longer than a description; 23 rows over two pages), the
// places (workspaces, projects — one reached only through a project role —, a project's milestones, the pools), the
// 201 of convert, the refusals (404 not in the inbox, 409 converted / dismissed, 404 not a target, 400 non-working day,
// 409 closed project as the exception middleware writes it, 503), the committee origin and the place's calendar. Generated from the DTOs with
// the API's JSON options by the scratch `apishape-cm2` tool — every row DTO is built with CM-1's own rule functions
// (CommitteeInboxRules) and every text comes from the class that holds it. Do not edit api-fixtures-cm2.json by hand;
// regenerate it.
import RAW from './api-fixtures-cm2.json';
import { ApiResponse } from '../../core/models/api-response.model';
import { AssignableUser } from '../../core/models/action-item.model';
import { WorkspaceCalendar } from '../../models/work-calendar.model';
import {
  CommitteeInboxConvertResult, CommitteeInboxCount, CommitteeInboxPage, CommitteeOrigin, ProjectTargetMilestones,
  ProjectTargetPage, WorkspaceTarget,
} from '../../models/committee-inbox.model';

/** The exception middleware's ProblemDetails (production: detail = title, the reason in `message`). */
export interface Cm2Problem {
  title: string;
  status: number;
  detail: string;
  message: string;
}

export interface Cm2Fixtures {
  /** ws1's calendar: KU Standard (Asia/Dubai), Monday–Friday, National Day 2–3 Dec 2026 off. */
  calendar: ApiResponse<WorkspaceCalendar>;
  me: { userId: string; displayName: string; email: string };
  ids: {
    ws1: string; ws2: string; ws3: string; p1: string; p2: string;
    msGeneral: string; msDesign: string; msRollout: string; item: string;
  };
  limits: { titleMax: number; descriptionMax: number; reasonMax: number; pageSize: number; maxPageSize: number };
  countZero: ApiResponse<CommitteeInboxCount>;
  countThree: ApiResponse<CommitteeInboxCount>;
  countSeven: ApiResponse<CommitteeInboxCount>;
  /** 23 open rows. */
  countMany: ApiResponse<CommitteeInboxCount>;
  countUnavailable: ApiResponse<CommitteeInboxCount>;
  /** 101 English (markup, due 17 Dec, High), 102 Arabic (no due date, meeting 5 Jan 2027), 103 long text (cut, due Sat 12 Dec). */
  pageThree: ApiResponse<CommitteeInboxPage>;
  pageSeven: ApiResponse<CommitteeInboxPage>;
  /** Rows 1–20 of 23. */
  pageMany1: ApiResponse<CommitteeInboxPage>;
  /** Rows 21–23 of 23. */
  pageMany2: ApiResponse<CommitteeInboxPage>;
  /** All 23 on one page of 50 (the look-up after a 404 / 409). */
  pageMaxAll: ApiResponse<CommitteeInboxPage>;
  pageEmpty: ApiResponse<CommitteeInboxPage>;
  pageUnavailable: ApiResponse<CommitteeInboxPage>;
  /** Digital Services (ws1), VP Research Office (ws2, private). */
  workspaceTargets: ApiResponse<WorkspaceTarget[]>;
  workspaceTargetsNone: ApiResponse<WorkspaceTarget[]>;
  /** PRJ-2026-031 (p1, ws1, Active), PRJ-2026-044 (p2, ws3, On Hold, reached only through a project role). */
  projectTargets: ApiResponse<ProjectTargetPage>;
  projectTargetsNone: ApiResponse<ProjectTargetPage>;
  /** p1: General, Design (2 Nov – 31 Dec), Roll-out (4 Jan – 31 Mar 2027). */
  milestones: ApiResponse<ProjectTargetMilestones>;
  /** u-me, u-sara, u-khalid. */
  assigneesWorkspace: ApiResponse<AssignableUser[]>;
  /** u-me, u-lina. */
  assigneesProject: ApiResponse<AssignableUser[]>;
  /** Row 101 → ACT-120 in Digital Services. */
  converted: ApiResponse<CommitteeInboxConvertResult>;
  rowNotFound: ApiResponse<unknown>;
  alreadyConverted: ApiResponse<unknown>;
  alreadyDismissed: ApiResponse<unknown>;
  notAWorkspaceTarget: ApiResponse<unknown>;
  assigneeNotInPool: ApiResponse<unknown>;
  nonWorkingDay: ApiResponse<unknown>;
  closedProject: Cm2Problem;
  unavailable: ApiResponse<unknown>;
  reasonTooLong: ApiResponse<unknown>;
  origin: ApiResponse<CommitteeOrigin>;
  originArabic: ApiResponse<CommitteeOrigin>;
  /** No meeting or action number. */
  originBare: ApiResponse<CommitteeOrigin>;
  originNone: ApiResponse<unknown>;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function cm2(): Cm2Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as Cm2Fixtures;
}
