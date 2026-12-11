import { ProjectMeetingStatusName, ProjectMeetingSummary } from '../../models/project-meeting.model';

/**
 * WO-2026-14 MM-4: the client's checks of a minutes file before it is sent, the status words and
 * the polling interval of the Meetings view.
 *
 * Client copy of `ProjectMeetingRules.MeetingExtensions` / `TitleMax` / `FileMissingMessage` /
 * `FileEmptyMessage` / `FileTypeMessage` / `FileSizeMessage` and `DocumentService.MaxFileSizeBytes`
 * — **change both together**. The server's checks stay the final word (it also reads the file's
 * first bytes); these only spare the user a refused upload.
 */

/** The file types the import reads (WO-2026-14 Q5). */
export const MEETING_FILE_EXTENSIONS: readonly string[] = ['.pdf', '.docx'];
/** The `accept` attribute of the file input. */
export const MEETING_FILE_ACCEPT = MEETING_FILE_EXTENSIONS.join(',');
/** 10 MB — `DocumentService.MaxFileSizeBytes`. */
export const MEETING_FILE_MAX_BYTES = 10 * 1024 * 1024;
/** The meeting's title (`ProjectMeetingRules.TitleMax`). */
export const MEETING_TITLE_MAX = 255;

export const MEETING_FILE_MISSING = 'Choose the minutes file to import.';
export const MEETING_FILE_EMPTY = 'The file is empty.';
export const MEETING_FILE_TYPE = 'Only PDF and Word (.docx) files can be imported as minutes.';
export const MEETING_FILE_SIZE = 'The file is larger than 10 MB.';

/**
 * WO-2026-14 Q3: the one sentence shown before an upload — where the document goes. The model
 * the document service uses today is hosted outside the university; the sentence must never say
 * or suggest that the document stays inside it.
 */
export const MEETING_UPLOAD_DESTINATION =
  'The file is sent to the document parsing service (ConverterAPI), which passes it to an AI model hosted outside the university to be read.';

/** The second sentence before an upload, below the first (the owner's words, 2026-12-11). */
export const MEETING_UPLOAD_CONFIDENTIAL = 'Do not upload minutes that are marked confidential.';

/** A Processing row refreshes itself this often while the Meetings view is on screen (WO-2026-14 MM-4). */
export const MEETING_POLL_MS = 5000;

/** The extension in lower case with its dot, or "". */
function extensionOf(name: string): string {
  const dot = name.lastIndexOf('.');
  return dot >= 0 ? name.slice(dot).toLowerCase() : '';
}

/** Why `file` cannot be imported, in the server's words and order (`ProjectMeetingRules.FileProblem`); null = it may be sent. */
export function meetingFileProblem(file: Pick<File, 'name' | 'size'> | null | undefined): string | null {
  if (!file || !(file.name ?? '').trim()) return MEETING_FILE_MISSING;
  if (file.size <= 0) return MEETING_FILE_EMPTY;
  if (file.size > MEETING_FILE_MAX_BYTES) return MEETING_FILE_SIZE;
  if (!MEETING_FILE_EXTENSIONS.includes(extensionOf(file.name))) return MEETING_FILE_TYPE;
  return null;
}

/** The content types the server accepts for the two extensions (`DocumentService`'s list). */
const MEETING_CONTENT_TYPES: Readonly<Record<string, string>> = {
  '.pdf': 'application/pdf',
  '.docx': 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
};

/**
 * The file as it is sent. A browser that does not know an extension gives the file no type, and
 * the part would then go as `application/octet-stream`, which the server refuses; such a file is
 * sent with its extension's type (the server still checks its first bytes). A known type is never
 * changed.
 */
export function meetingUploadFile(file: File): File {
  if (file.type) return file;
  const type = MEETING_CONTENT_TYPES[extensionOf(file.name)];
  return type ? new File([file], file.name, { type, lastModified: file.lastModified }) : file;
}

/** The title sent with the file: trimmed, empty = none (the server then takes the minutes' title, else the file name). */
export function meetingUploadTitle(value: string | null | undefined): string | null {
  const t = (value ?? '').trim();
  return t ? t.slice(0, MEETING_TITLE_MAX) : null;
}

export const MEETING_STATUS_LABELS: Record<ProjectMeetingStatusName, string> = {
  processing: 'Processing',
  readyForReview: 'Ready for review',
  completed: 'Completed',
  failed: 'Failed',
};

export function meetingStatusLabel(status: ProjectMeetingStatusName | string): string {
  return MEETING_STATUS_LABELS[status as ProjectMeetingStatusName] ?? status;
}

/** "Reading the minutes…" or "Reading the minutes — page 2 of 5". */
export function meetingProgressLabel(m: Pick<ProjectMeetingSummary, 'pagesDone' | 'pagesTotal'>): string {
  const total = m.pagesTotal ?? 0;
  if (total > 0) return `Reading the minutes — page ${Math.min(m.pagesDone ?? 0, total)} of ${total}`;
  return 'Reading the minutes…';
}

/** "6 proposed · 0 created" (skipped only when there are some). */
export function meetingCountsLabel(m: Pick<ProjectMeetingSummary, 'proposedCount' | 'createdCount' | 'skippedCount'>): string {
  const parts = [`${m.proposedCount} proposed`, `${m.createdCount} created`];
  if (m.skippedCount > 0) parts.push(`${m.skippedCount} skipped`);
  return parts.join(' · ');
}

/** A date-only value (`yyyy-MM-dd`) as "8 Dec 2026", read without a time zone (never shifted a day). */
export function meetingDayLabel(value: string | null | undefined): string | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(value ?? '');
  if (!m) return null;
  const month = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'][Number(m[2]) - 1];
  return month ? `${Number(m[3])} ${month} ${m[1]}` : null;
}
