import {
  MAX_FILES_PER_RECORD, STAGED_FILE_ACCEPT, STAGED_FILE_MAX_BYTES, fileBaseName, formatFileSize, stageFiles,
} from './staged-files.util';

const file = (name: string, size = 10) => new File([new Uint8Array(size)], name);

// 2026-12-08: the client checks of files staged before their record exists (action updates,
// status updates, new decisions). The server's upload checks stay the final word.
describe('staged-files.util', () => {
  it('accepts the server\'s types, any case, and keeps the earlier files first', () => {
    const earlier = file('notes.pdf');
    const r = stageFiles([earlier], [file('Plan.DOCX'), file('sheet.xlsx'), file('deck.pptx')], 10, 'update');
    expect(r.files.map(f => f.name)).toEqual(['notes.pdf', 'Plan.DOCX', 'sheet.xlsx', 'deck.pptx']);
    expect(r.error).toBeNull();
    expect(STAGED_FILE_ACCEPT).toBe('.pdf,.doc,.docx,.xls,.xlsx,.ppt,.pptx');
    expect(MAX_FILES_PER_RECORD).toBe(10);
  });

  it('names every file it refuses, and why, in one sentence', () => {
    const big = { name: 'big.pdf', size: STAGED_FILE_MAX_BYTES + 1 } as File;
    const r = stageFiles([], [file('run.exe'), file('noext'), big, file('empty.pdf', 0), file('ok.pdf')], 10, 'decision');
    expect(r.files.map(f => f.name)).toEqual(['ok.pdf']);
    expect(r.error).toBe('Not attached — run.exe: only PDF, Word, Excel and PowerPoint files; ' +
      'noext: only PDF, Word, Excel and PowerPoint files; big.pdf: larger than 10 MB; empty.pdf: empty file.');
  });

  it('stops at the cap and says so per record', () => {
    const r = stageFiles([file('a.pdf')], [file('b.pdf'), file('c.pdf')], 2, 'decision');
    expect(r.files.map(f => f.name)).toEqual(['a.pdf', 'b.pdf']);
    expect(r.error).toBe('Not attached — c.pdf: at most 2 files per decision.');
  });

  it('takes the display name from the file name, at most 255 characters', () => {
    expect(fileBaseName('minutes.pdf')).toBe('minutes');
    expect(fileBaseName('plan.v2.docx')).toBe('plan.v2');
    expect(fileBaseName('.hidden')).toBe('.hidden');
    expect(fileBaseName('x'.repeat(300) + '.pdf').length).toBe(255);
  });

  it('formats sizes', () => {
    expect(formatFileSize(512)).toBe('512 B');
    expect(formatFileSize(2048)).toBe('2.0 KB');
    expect(formatFileSize(3 * 1024 * 1024)).toBe('3.0 MB');
  });
});
