import { TestBed } from '@angular/core/testing';
import { o5 } from '../testing/o5-fixtures';
import { ConvertResultView, recoveredResult } from './addin-convert-runner';
import { AddinConvertResultComponent } from './addin-convert-result.component';
import { PROJECT_FILES_SENTENCE } from './convert-email';

const ITEM = o5().itemPartial.data;
const ITEM_VIEW: ConvertResultView = {
  type: 'ActionItem',
  code: ITEM.actionItem.actionId,
  title: ITEM.actionItem.title,
  url: `https://apps.example.invalid/actiontracker/actions/${ITEM.actionItem.id}/view`,
  statusLabel: ITEM.actionItem.statusLabel,
  files: ITEM.files.map(f => ({ name: f.fileName, size: f.size, attached: f.status === 'attached', reason: f.reason ?? null })),
  descriptionCut: ITEM.descriptionCut,
  emailTextCut: ITEM.emailTextCut,
  recovered: false,
};

function render(view: ConvertResultView) {
  const f = TestBed.createComponent(AddinConvertResultComponent);
  f.componentRef.setInput('view', view);
  f.detectChanges();
  const el = f.nativeElement as HTMLElement;
  const text = (sel: string) => (el.querySelector(sel)?.textContent ?? '').replace(/\s+/g, ' ').trim();
  return { f, el, text };
}

describe('AddinConvertResultComponent (WO-2026-13 O-5)', () => {
  it('the record, a link that opens it in the browser, each file attached or not with the reason, the cut texts', () => {
    const { el, text } = render(ITEM_VIEW);
    expect(text('#addin-result-code')).toBe('ACT-161');
    expect(text('#addin-result-title')).toBe('Library wing refit — revised floor plan <phase 2>');
    const open = el.querySelector('#addin-result-open') as HTMLAnchorElement;
    expect(open.getAttribute('href')).toBe(ITEM_VIEW.url);
    expect(open.target).toBe('_blank');
    expect(open.rel).toBe('noopener noreferrer');
    expect(text('#addin-result-open')).toBe('Open in KUmmand Center (opens in your browser)');
    expect([...el.querySelectorAll('#addin-result-files li')].map(li => li.textContent!.replace(/\s+/g, ' ').trim())).toEqual([
      'Floor plan phase 2.pdf, 2.3 MB, Attached',
      `Cost sheet.xlsx, 47 KB, Not attached: ${ITEM.files[1].reason}`,
    ]);
    expect(text('#addin-result-cut')).toContain('longer than 5,000 characters and was cut');
    expect(text('#addin-result-text-cut')).toContain('100,000 characters');
    expect(el.querySelector('#addin-result-draft')).toBeNull();
    expect(el.querySelector('#addin-result-recovered')).toBeNull();
  });

  it('no file ticked: says so', () => {
    const { text } = render({ ...ITEM_VIEW, files: [], descriptionCut: false, emailTextCut: false });
    expect(text('#addin-result-no-files')).toBe('No files were attached.');
  });

  it('a project: a Draft, files are not kept (AM-3)', () => {
    const p = o5().projectCreated.data;
    const { text } = render({
      type: 'Project', code: p.project.projectCode, title: p.project.name, url: 'https://apps.example.invalid/p', statusLabel: p.project.statusLabel,
      files: [], descriptionCut: false, emailTextCut: false, recovered: false,
    });
    expect(text('#addin-result-draft')).toBe('The project is a Draft. Submit it for approval from KUmmand Center.');
    expect(text('#addin-result-no-files')).toBe(PROJECT_FILES_SENTENCE);
  });

  it('found after a lost answer: said, and the files are not claimed', () => {
    const { el, text } = render(recoveredResult(o5().linksAfterItem.data[0]));
    expect(text('#addin-result-recovered')).toContain('Check its files in KUmmand Center');
    expect(el.querySelector('#addin-result-files-title')).toBeNull();
  });

  it('Create another', () => {
    const { f, el } = render(ITEM_VIEW);
    let n = 0;
    f.componentInstance.another.subscribe(() => n++);
    (el.querySelector('#addin-result-another') as HTMLButtonElement).click();
    expect(n).toBe(1);
  });
});
