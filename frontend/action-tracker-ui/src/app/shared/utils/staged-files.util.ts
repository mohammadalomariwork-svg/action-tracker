/**
 * Files picked in a form before the record they belong to exists (2026-12-08).
 *
 * Used where a new record and its files are saved together: an action update
 * (WO-2026-11 A-4), a project status update and a new project decision. The record
 * is created first, then the files are uploaded to it — each one through
 * `POST /api/documents`, whose checks stay the final word (type, 10 MB, 10 per record).
 * The checks here only spare the user a refused upload.
 */

/** The extensions the server accepts (`DocumentService`'s whitelist — change both together). */
export const STAGED_FILE_EXTENSIONS: readonly string[] = ['.pdf', '.doc', '.docx', '.xls', '.xlsx', '.ppt', '.pptx'];
/** The `accept` attribute of the file input. */
export const STAGED_FILE_ACCEPT = STAGED_FILE_EXTENSIONS.join(',');
/** 10 MB, the server's limit per file. */
export const STAGED_FILE_MAX_BYTES = 10 * 1024 * 1024;
/** The server's cap per record (`MaxDocumentsPerEntity`). */
export const MAX_FILES_PER_RECORD = 10;

export interface StagedFilesResult {
  /** The files staged after the pick, the earlier ones first. */
  files: File[];
  /** One sentence naming every file that was not staged, or null. */
  error: string | null;
}

/**
 * Adds `picked` to `current`: each file must have an accepted extension, hold something,
 * stay within 10 MB and fit under `max`. `perWhat` names the record in the cap message
 * ("update", "decision").
 */
export function stageFiles(current: readonly File[], picked: readonly File[], max: number, perWhat: string): StagedFilesResult {
  const problems: string[] = [];
  const files = [...current];
  for (const file of picked) {
    const ext = file.name.includes('.') ? file.name.slice(file.name.lastIndexOf('.')).toLowerCase() : '';
    if (!STAGED_FILE_EXTENSIONS.includes(ext)) problems.push(`${file.name}: only PDF, Word, Excel and PowerPoint files`);
    else if (file.size > STAGED_FILE_MAX_BYTES) problems.push(`${file.name}: larger than 10 MB`);
    else if (file.size === 0) problems.push(`${file.name}: empty file`);
    else if (files.length >= max) problems.push(`${file.name}: at most ${max} files per ${perWhat}`);
    else files.push(file);
  }
  return { files, error: problems.length ? 'Not attached — ' + problems.join('; ') + '.' : null };
}

/** "minutes.pdf" → "minutes" (the document's display name, at most 255 characters). */
export function fileBaseName(fileName: string): string {
  const dot = fileName.lastIndexOf('.');
  return (dot > 0 ? fileName.slice(0, dot) : fileName).slice(0, 255);
}

/** 512 → "512 B", 2048 → "2.0 KB", 3 MB → "3.0 MB". */
export function formatFileSize(bytes: number): string {
  if (bytes < 1024) return bytes + ' B';
  if (bytes < 1024 * 1024) return (bytes / 1024).toFixed(1) + ' KB';
  return (bytes / (1024 * 1024)).toFixed(1) + ' MB';
}
