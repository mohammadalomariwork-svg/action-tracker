// WO-2026-14 MM-4 responses for specs: the AI document parsing settings (`GET` / `PUT /api/document-ai-config`, the
// test call, `GET /api/document-ai/status`) and a project's meetings (`/api/projects/{id}/meetings`: lists for a
// manager, a viewer and a closed project, the 202 of an upload and a retry, the refreshes of a processing meeting,
// and every refusal of the upload and the retry). Generated from MM-1's and MM-2's DTOs — each built with the server's
// own rules and texts (DocumentAiRules, ConverterMessages, ProjectMeetingRules, the exception classes) — and serialised
// with the API's JSON options (enum names, null properties left out) by the scratch `apishape-mm4` tool: the JSON the
// API really sends. Do not edit api-fixtures-mm4.json by hand; regenerate it.
import RAW from './api-fixtures-mm4.json';
import { ApiResponse } from '../../core/models/api-response.model';
import { DocumentAiConfig, DocumentAiStatus, DocumentAiTestResult } from '../../models/document-ai.model';
import { ProjectMeetingDetail, ProjectMeetingDuplicate, ProjectMeetingList } from '../../models/project-meeting.model';

/** An `ApiResponse` refusal (`success: false` + `message`). */
export interface Mm4Refusal { success: false; message: string; data?: unknown }

/** A refusal written by the exception middleware (`ProblemDetails` + `message`). */
export interface Mm4Problem { title: string; status: number; detail: string; message: string }

/** FluentValidation's 400 (`ValidationProblemDetails`): field names as the DTO's properties (PascalCase). */
export interface Mm4Invalid { title: string; status: number; errors: Record<string, string[]> }

export interface Mm4Fixtures {
  ids: {
    project: string; closedProject: string; me: string; other: string;
    processing: string; ready: string; completed: string; failedMine: string; failedOther: string; arabic: string; new: string;
  };
  limits: {
    titleMax: number; extensions: string[]; fileMaxBytes: number;
    maxWaitMin: number; maxWaitMax: number; importsMin: number; importsMax: number; baseUrlMax: number; apiKeyMax: number;
  };
  /** `ProjectMeetingRules`' file sentences. */
  messages: { fileMissing: string; fileEmpty: string; fileType: string; fileSize: string };

  /** Nothing saved yet: no address, no key, off (two problems). */
  configNew: ApiResponse<DocumentAiConfig>;
  /** Address, key, on and working. */
  configOn: ApiResponse<DocumentAiConfig>;
  /** Saved, switched off (45 minutes, 5 an hour). */
  configOff: ApiResponse<DocumentAiConfig>;
  /** On, but the server has no `SecretProtection:Key`: not active, cannot be switched on. */
  configNoProtector: ApiResponse<DocumentAiConfig>;
  /** The saved key cannot be read with this server's key. */
  configKeyUnreadable: ApiResponse<DocumentAiConfig>;
  /** The PUT's answers (with "AI document parsing settings saved."). */
  saved: ApiResponse<DocumentAiConfig>;
  savedOff: ApiResponse<DocumentAiConfig>;
  /** 400: BaseUrl and MaxWaitMinutes refused. */
  invalid: Mm4Invalid;
  /** 422: switching on without an address or a key. */
  cannotEnable: Mm4Refusal;
  /** 422: a key sent while the server cannot protect it. */
  keyCannotBeSaved: Mm4Refusal;
  /** 409: two saves at once. */
  saveConflict: Mm4Refusal;
  /** The test call: everything answered; the key refused (with the service's own text, markup included); unreachable; no address. */
  testOk: ApiResponse<DocumentAiTestResult>;
  testBadKey: ApiResponse<DocumentAiTestResult>;
  testUnreachable: ApiResponse<DocumentAiTestResult>;
  testNoAddress: ApiResponse<DocumentAiTestResult>;
  statusOn: ApiResponse<DocumentAiStatus>;
  statusOff: ApiResponse<DocumentAiStatus>;

  /**
   * Six meetings in the server's order: processing (page 2 of 5, mine), failed (mine — `canRetry`), ready for review (a
   * title with markup), ready for review (Arabic title, number and uploader), completed, failed (someone else's).
   */
  listManager: ApiResponse<ProjectMeetingList>;
  /** The same for someone who only sees the project: no flags. */
  listViewer: ApiResponse<ProjectMeetingList>;
  /** The same on a completed project: `closedReason`, `canDelete` only. */
  listClosed: ApiResponse<ProjectMeetingList>;
  listEmpty: ApiResponse<ProjectMeetingList>;
  listEmptyViewer: ApiResponse<ProjectMeetingList>;
  /** The 202 of an upload (no title; with the title "Steering committee 15"). */
  uploaded: ApiResponse<ProjectMeetingDetail>;
  uploadedTitled: ApiResponse<ProjectMeetingDetail>;
  /** The new meeting on later reads: page 3 of 7; ready for review; failed. */
  processingPages: ApiResponse<ProjectMeetingDetail>;
  readyDetail: ApiResponse<ProjectMeetingDetail>;
  failedDetail: ApiResponse<ProjectMeetingDetail>;
  /** The 202 of a retry of `failedMine`. */
  retried: ApiResponse<ProjectMeetingDetail>;
  /** 409 with who and when (Q12). */
  duplicate: Mm4Refusal & { data: ProjectMeetingDuplicate };
  /** 409: an import already running for the project. */
  inProgress: Mm4Refusal;
  /** 429: the hourly limit. */
  limit: Mm4Refusal;
  /** 400: the file. */
  fileType: Mm4Refusal;
  fileContent: Mm4Refusal;
  fileSize: Mm4Refusal;
  /** 503: the feature off. */
  featureOff: Mm4Refusal;
  /** 409: the project closed. */
  projectClosed: Mm4Refusal;
  /** 403: not a manager; a retry by someone other than the uploader. */
  forbidden: Mm4Problem;
  retryUploaderOnly: Mm4Problem;
  /** 409: a retry of an import that did not fail. */
  retryNotFailed: Mm4Refusal;
  /** 404. */
  meetingNotFound: Mm4Refusal;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function mm4(): Mm4Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as Mm4Fixtures;
}
