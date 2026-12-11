import {
  MEETING_FILE_MAX_BYTES, MEETING_UPLOAD_CONFIDENTIAL, MEETING_UPLOAD_DESTINATION, meetingCountsLabel, meetingDayLabel, meetingFileProblem,
  meetingProgressLabel, meetingStatusLabel, meetingUploadFile, meetingUploadTitle,
} from './project-meeting-rules.util';
// Generated from the DTOs with the API's JSON options (scratch apishape-mm4): the server's own sentences and limits.
import { mm4 } from '../testing/mm4-fixtures';

// WO-2026-14 MM-4: the client copy of ProjectMeetingRules' file checks — the server's sentences, in its order.
describe('project-meeting-rules.util (WO-2026-14 MM-4)', () => {
  const F = mm4();
  const file = (name: string, size: number) => ({ name, size });

  it('keeps the server\'s limits and sentences', () => {
    expect(MEETING_FILE_MAX_BYTES).toBe(F.limits.fileMaxBytes);
    expect(meetingFileProblem(null)).toBe(F.messages.fileMissing);
    expect(meetingFileProblem(file('  ', 10))).toBe(F.messages.fileMissing);
    expect(meetingFileProblem(file('a.pdf', 0))).toBe(F.messages.fileEmpty);
    expect(meetingFileProblem(file('a.pdf', F.limits.fileMaxBytes + 1))).toBe(F.messages.fileSize);
    expect(meetingFileProblem(file('a.doc', 10))).toBe(F.messages.fileType);
    expect(meetingFileProblem(file('a', 10))).toBe(F.messages.fileType);
  });

  it('checks in the server\'s order: size before type', () => {
    expect(meetingFileProblem(file('a.txt', F.limits.fileMaxBytes + 1))).toBe(F.messages.fileSize);
    expect(meetingFileProblem(file('a.txt', 0))).toBe(F.messages.fileEmpty);
  });

  it('accepts .pdf and .docx in any case, up to 10 MB', () => {
    for (const ext of F.limits.extensions) expect(meetingFileProblem(file('Minutes' + ext.toUpperCase(), F.limits.fileMaxBytes))).toBeNull();
  });

  it('types an untyped file by its extension, and never changes a known type', () => {
    expect(meetingUploadFile(new File(['x'], 'a.pdf', { type: '' })).type).toBe('application/pdf');
    expect(meetingUploadFile(new File(['x'], 'a.PDF', { type: '' })).type).toBe('application/pdf');
    const typed = new File(['x'], 'a.pdf', { type: 'application/x-pdf' });
    expect(meetingUploadFile(typed)).toBe(typed);
    const unknown = new File(['x'], 'a.txt', { type: '' });
    expect(meetingUploadFile(unknown)).toBe(unknown);
  });

  it('sends a trimmed title, none when empty, at most 255 characters', () => {
    expect(meetingUploadTitle('  ITSC 15 ')).toBe('ITSC 15');
    expect(meetingUploadTitle('   ')).toBeNull();
    expect(meetingUploadTitle(null)).toBeNull();
    expect(meetingUploadTitle('x'.repeat(300))!.length).toBe(F.limits.titleMax);
  });

  it('says where the document goes (Q3) and never that it stays inside the university', () => {
    expect(MEETING_UPLOAD_DESTINATION).toContain('ConverterAPI');
    expect(MEETING_UPLOAD_DESTINATION).toContain('hosted outside the university');
    expect(MEETING_UPLOAD_DESTINATION.toLowerCase()).not.toMatch(/stays|within the university|inside the university|on campus|internal/);
  });

  it('asks, in a second sentence, that minutes marked confidential are not uploaded (the owner\'s words)', () => {
    expect(MEETING_UPLOAD_CONFIDENTIAL).toBe('Do not upload minutes that are marked confidential.');
    expect(MEETING_UPLOAD_CONFIDENTIAL.toLowerCase()).not.toMatch(/stays|within the university|inside the university|on campus|internal/);
  });

  it('words the status, the progress, the counts and a date-only day', () => {
    expect(['processing', 'readyForReview', 'completed', 'failed'].map(meetingStatusLabel))
      .toEqual(['Processing', 'Ready for review', 'Completed', 'Failed']);
    expect(meetingProgressLabel({})).toBe('Reading the minutes…');
    expect(meetingProgressLabel({ pagesDone: 9, pagesTotal: 5 })).toBe('Reading the minutes — page 5 of 5');
    expect(meetingCountsLabel({ proposedCount: 6, createdCount: 0, skippedCount: 0 })).toBe('6 proposed · 0 created');
    expect(meetingCountsLabel({ proposedCount: 0, createdCount: 4, skippedCount: 1 })).toBe('0 proposed · 4 created · 1 skipped');
    expect(meetingDayLabel('2026-12-01')).toBe('1 Dec 2026');
    expect(meetingDayLabel(undefined)).toBeNull();
    expect(meetingDayLabel('Dec 1')).toBeNull();
  });
});
