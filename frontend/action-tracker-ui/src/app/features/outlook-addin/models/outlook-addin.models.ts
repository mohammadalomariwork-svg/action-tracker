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
