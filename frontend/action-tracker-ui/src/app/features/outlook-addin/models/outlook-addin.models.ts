import { ActionItem, AssignableUser } from '../../../core/models/action-item.model';
import { MilestoneStatusName } from '../../projects/models/milestone.models';
import { ProjectResponse, ProjectStatus } from '../../projects/models/project.models';

/**
 * WO-2026-13 O-3: the Outlook add-in's task pane — its models.
 *
 * `OutlookAddinContext` is `OutlookAddinContextDto` of `GET /api/outlook-addin/context` (O-1) as the API writes it
 * (camelCase). Each `can…` flag is true only when the permission is held and at least one place exists where that
 * create would be accepted, so the pane never offers a path that leads nowhere.
 */
export interface OutlookAddinUser {
  userId: string;
  name: string;
  email: string;
}

export interface RecordFileRules {
  acceptsFiles: boolean;
  /** How many files one record may hold; left out (null) = no cap. */
  maxFiles?: number | null;
}

export interface OutlookAddinDocumentLimits {
  maxFileSizeBytes: number;
  allowedExtensions: string[];
  allowedContentTypes: string[];
  actionItem: RecordFileRules;
  project: RecordFileRules;
}

export interface OutlookAddinContext {
  user: OutlookAddinUser;
  canCreateActionItem: boolean;
  canCreateProject: boolean;
  canAddToProject: boolean;
  documents: OutlookAddinDocumentLimits;
  /** The web app's base address, without a trailing slash. */
  webAppBaseUrl: string;
}

/**
 * WO-2026-13 O-4: one record created from an e-mail, as `GET /api/outlook-addin/links` (O-1) answers it — only records
 * the caller may see, each through its own query filters; newest first. `status` is the enum's camelCase name,
 * `statusLabel` its words; `url` opens the record in the web app.
 */
export interface EmailLinkRecord {
  entityType: 'ActionItem' | 'Project';
  entityId: string;
  code: string;
  title: string;
  status: string;
  statusLabel: string;
  url: string;
  linkedAt: string;
}

/** The pane's "Already in KUmmand Center" list. */
export type EmailLinksState =
  | { kind: 'idle' }
  | { kind: 'loading' }
  | { kind: 'ready'; records: EmailLinkRecord[] }
  | { kind: 'failed'; message: string };

/** The three things the pane can make from an e-mail (O-5's forms). */
export type ConvertKind = 'action-item' | 'project-item' | 'project';

/** Where the pane is running, as Office.js reports it. */
export type OfficeHostState =
  /** Inside Outlook. */
  | 'outlook'
  /** Inside another Office application (the manifest names only Outlook). */
  | 'other-host'
  /** In a plain browser tab: Office.js loaded, no host. */
  | 'outside'
  /** Office.js could not be loaded or did not become ready. */
  | 'unavailable';

/** The pane's screens, as child routes of `/outlook-addin`. */
export type AddinScreen = 'start' | 'sign-in' | 'home' | 'no-access' | 'open-from-outlook';

/** What a sign-in step ends with: the screen to show and, optionally, a sentence for it. */
export interface AddinOutcome {
  screen: AddinScreen;
  message?: string;
  /** For the start screen: the problem is temporary and "Try again" may help. */
  retry?: boolean;
}

/**
 * The one message the sign-in dialog sends to the pane with `messageParent`.
 * `source` tells it apart from anything else a dialog could post.
 */
export type AuthDialogMessage =
  | { source: typeof AUTH_DIALOG_SOURCE; status: 'ok'; accessToken: string }
  | { source: typeof AUTH_DIALOG_SOURCE; status: 'error'; message: string };

export const AUTH_DIALOG_SOURCE = 'kummand-addin-auth';

/** What opening the sign-in dialog ends with, from the pane's side. */
export type AuthDialogResult =
  | { status: 'ok'; accessToken: string }
  | { status: 'error'; message: string }
  | { status: 'closed' };

// ── WO-2026-13 O-5: the convert forms — create targets (O-1) and conversions (O-2), as the API writes them ──────────

/** `GET /targets/workspaces?for=`: what is to be created. */
export type WorkspaceTargetFor = 'actionItem' | 'project';

/**
 * A workspace where the create would be accepted for the caller (`WorkspaceTargetDto`). The two flags are sent for
 * `for=project` only: the caller is on its Project Managers list; a strategic project is possible there.
 */
export interface WorkspaceTarget {
  workspaceId: string;
  title: string;
  isPrivate: boolean;
  isOnProjectManagersList?: boolean;
  canCreateStrategicProject?: boolean;
}

/**
 * A project the caller may add an action item to today (`ProjectTargetDto`). `canOpenWorkspace` false = reached only
 * through a project role: the pane calls no `/workspaces/{id}/…` route for it.
 */
export interface ProjectTarget {
  projectId: string;
  projectCode: string;
  name: string;
  workspaceId: string;
  workspaceTitle: string;
  status: ProjectStatus;
  statusLabel: string;
  canOpenWorkspace: boolean;
  plannedStartDate: string;
  plannedEndDate: string;
}

/** One page of project targets, ordered by name then code (`ProjectTargetPageDto`). */
export interface ProjectTargetPage {
  items: ProjectTarget[];
  totalCount: number;
  page: number;
  pageSize: number;
}

/** A live milestone of a project target with its planned window (`MilestoneTargetDto`). */
export interface MilestoneTarget {
  milestoneId: string;
  milestoneCode: string;
  name: string;
  plannedStartDate: string;
  plannedDueDate: string;
  isGeneral: boolean;
  status: MilestoneStatusName;
  statusLabel: string;
}

/** `GET /targets/projects/{id}/milestones` (`ProjectTargetMilestonesDto`). */
export interface ProjectTargetMilestones {
  projectId: string;
  plannedStartDate: string;
  plannedEndDate: string;
  hasGeneralMilestone: boolean;
  milestones: MilestoneTarget[];
}

/** Whether one address of the e-mail belongs to someone in the place's assignee pool (`AddressMatchDto`). */
export interface AddressMatch {
  email: string;
  assignable: boolean;
  /** Only when assignable. */
  userId?: string;
  userName?: string;
}

/** `POST /targets/assignees` (`AssigneeTargetsDto`; O-6-02: place and addresses in the body): the pool the web forms use, and the e-mail's addresses in it. */
export interface AssigneeTargets {
  pool: AssignableUser[];
  addresses: AddressMatch[];
}

/** The `email` block of a conversion payload (`EmailMessageDto`): plain text, data only. */
export interface EmailMessagePayload {
  internetMessageId: string;
  conversationId?: string;
  subject?: string;
  senderName?: string;
  senderEmail?: string;
  receivedAt?: string;
  /** The e-mail's text, kept on the e-mail link (AM-3). */
  bodyText?: string;
}

/** What became of one file sent with a conversion (`ConvertedFileDto`). */
export interface ConvertedFile {
  fileName: string;
  size: number;
  status: 'attached' | 'skipped';
  /** Why it was skipped — DocumentService's own message. */
  reason?: string;
  documentId?: string;
}

/** `POST /api/outlook-addin/action-items` (`EmailActionItemResultDto`). */
export interface EmailActionItemResult {
  actionItem: ActionItem;
  emailLinkId: string;
  descriptionCut: boolean;
  emailTextCut: boolean;
  files: ConvertedFile[];
}

/** `POST /api/outlook-addin/projects` (`EmailProjectResultDto`); always a Draft project, no files kept (AM-3). */
export interface EmailProjectResult {
  project: ProjectResponse;
  emailLinkId: string;
  descriptionCut: boolean;
  emailTextCut: boolean;
  files: ConvertedFile[];
}
