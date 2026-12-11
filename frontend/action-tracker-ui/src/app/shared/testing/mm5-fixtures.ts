// WO-2026-14 MM-5 responses for specs: a meeting's review and convert (the MM-3 API under
// `/api/projects/{id}/meetings/{meetingId}`), the meeting as everyone reads it (MM-2), the project with its
// `meetingCount` (MM-5) and `GET /api/action-items/{id}/meeting`. Recorded through the API's own pipeline —
// controllers, model validation, the services, the exception middleware and the API's JSON options — by a scratch
// integration test (`ZzMm5FixtureRecorder`, not committed) on the test host's in-memory database: a project with a
// pool of seven people (two named alike, one Arabic name), a meeting of 14 proposed actions (one match, two
// candidates, a department, no owner, no date, a Saturday, outside a milestone, completed in the minutes, possibly
// tracked, markup and a script in the texts, an Arabic row, a past date, an empty title, a skipped row), a meeting
// without a date, one processing, one failed, one on a completed project; then the writes in order (confirm, too
// long, skip, restore, the meeting's fields, a partial convert, the fix, the rest, the same again, finish, re-open).
// `statuses` holds each answer's HTTP status. Do not edit api-fixtures-mm5.json by hand; record it again.
import RAW from './api-fixtures-mm5.json';
import { ApiResponse } from '../../core/models/api-response.model';
import { ProjectResponse } from '../../features/projects/models/project.models';
import {
  ActionItemMeeting, MeetingConvertResult, MeetingReview, ProjectMeetingDetail, ProjectMeetingList,
} from '../../models/project-meeting.model';

/** An `ApiResponse` refusal (`success: false` + `message`). */
export interface Mm5Refusal { success: false; message: string }

export interface Mm5Ids {
  project: string; closedProject: string; design: string; pilot: string;
  meetingA: string; meeting: string; noDate: string; processing: string; failed: string; closedMeeting: string;
  manualItem: string; lead: string; additional: string; viewer: string;
  khalid: string; mariam1: string; mariam2: string; fatima: string; sara: string;
  /** Meeting B's 14 rows in order (see the header). */
  rows: string[];
  noDateRow: string;
  /** The item created from row 5 (ACT-003). */
  createdItem: string;
  madeUp: string;
  [key: string]: unknown;
}

export interface Mm5Fixtures {
  ids: Mm5Ids;
  statuses: Record<string, number>;
  /** Meeting A's convert (one row → ACT-001, the "possibly tracked" item of row 9). */
  convertA: ApiResponse<MeetingConvertResult>;
  /** `GET /api/projects/{id}` for the lead (meetingCount 5), a viewer, an additional PM without ActionItems.Create, the closed project. */
  projectLead: ApiResponse<ProjectResponse>;
  projectViewer: ApiResponse<ProjectResponse>;
  projectAdditional: ApiResponse<ProjectResponse>;
  projectClosed: ApiResponse<ProjectResponse>;
  projectLeadAfter: ApiResponse<ProjectResponse>;
  /** `GET …/meetings/{id}`: meeting B (lead, viewer), without a date, processing, failed, on the closed project; 404. */
  detail: ApiResponse<ProjectMeetingDetail>;
  detailViewer: ApiResponse<ProjectMeetingDetail>;
  detailNoDate: ApiResponse<ProjectMeetingDetail>;
  detailProcessing: ApiResponse<ProjectMeetingDetail>;
  detailFailed: ApiResponse<ProjectMeetingDetail>;
  detailClosed: ApiResponse<ProjectMeetingDetail>;
  detailNotFound: Mm5Refusal;
  detailCompleted: ApiResponse<ProjectMeetingDetail>;
  detailCompletedViewer: ApiResponse<ProjectMeetingDetail>;
  /** `GET …/review`: the lead; the additional PM (`canConvert` false); no date; the closed project; 409 not read. */
  review: ApiResponse<MeetingReview>;
  reviewNoCreate: ApiResponse<MeetingReview>;
  reviewNoDate: ApiResponse<MeetingReview>;
  reviewClosed: ApiResponse<MeetingReview>;
  reviewNotReady: Mm5Refusal;
  reviewA: ApiResponse<MeetingReview>;
  /** Row 1 saved with the suggested Khalid; 400 for a 256-character title; row 14 skipped, then restored. */
  rowConfirmed: ApiResponse<MeetingReview>;
  rowTooLong: Mm5Refusal;
  rowSkipped: ApiResponse<MeetingReview>;
  rowRestored: ApiResponse<MeetingReview>;
  /** The meeting's fields saved; 400 for an empty title. */
  meetingSaved: ApiResponse<MeetingReview>;
  meetingNoTitle: Mm5Refusal;
  /** Rows 5 and 13: 5 created (ACT-003), 13 refused (no title — the web route's validation errors). */
  convertPartial: ApiResponse<MeetingConvertResult>;
  /** Row 13 given a title, then created (ACT-004); both sent again: answered as already created. */
  rowFixed: ApiResponse<MeetingReview>;
  convertRest: ApiResponse<MeetingConvertResult>;
  convertRepeated: ApiResponse<MeetingConvertResult>;
  /** 400: a meeting without a date; 403 (empty body): the additional PM without ActionItems.Create. */
  convertNoDateRow: Mm5Refusal;
  convertNoCreate: Record<string, never>;
  /** `GET /api/action-items/{id}/meeting`: ACT-003 (lead, viewer); the manual item (404); its committee origin (404). */
  itemMeeting: ApiResponse<ActionItemMeeting>;
  itemMeetingViewer: ApiResponse<ActionItemMeeting>;
  itemMeetingNone: Mm5Refusal;
  itemCommitteeNone: Mm5Refusal;
  /** Finish the review; the meeting then; convert refused (409); re-open. */
  completed: ApiResponse<MeetingReview>;
  convertFinished: Mm5Refusal;
  reopened: ApiResponse<MeetingReview>;
  /** The project's meetings (lead, viewer). */
  list: ApiResponse<ProjectMeetingList>;
  listViewer: ApiResponse<ProjectMeetingList>;
  [key: string]: unknown;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function mm5(): Mm5Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as Mm5Fixtures;
}
