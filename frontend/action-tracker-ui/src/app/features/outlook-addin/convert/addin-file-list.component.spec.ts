import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { OutlookAddinDocumentLimits, RecordFileRules } from '../models/outlook-addin.models';
import { ATTACHMENT_NOT_A_FILE_MESSAGE, MailAttachment } from '../models/outlook-mail.models';
import { o3 } from '../testing/o3-fixtures';
import { AddinFileListComponent } from './addin-file-list.component';
import { PROJECT_FILES_SENTENCE } from './convert-email';

const file = (id: string, name: string, size: number, kind: MailAttachment['kind'] = 'file'): MailAttachment =>
  ({ id, name, size, extension: name.includes('.') ? name.slice(name.lastIndexOf('.')).toLowerCase() : '', kind });

/** The fake mailbox's standard sample: two accepted, a picture, one too large, an attached e-mail. */
const STANDARD: MailAttachment[] = [
  file('att-1', 'Floor plan phase 2.pdf', 2_457_600),
  file('att-2', 'Cost sheet.xlsx', 48_128),
  file('att-3', 'Site photo.png', 1_310_720),
  file('att-4', 'Large drawing set.pdf', 12_582_912),
  file('att-5', 'Earlier thread', 35_840, 'item'),
];

@Component({
  standalone: true,
  imports: [AddinFileListComponent],
  template: `<app-addin-file-list idPrefix="t" [attachments]="attachments()" [limits]="limits" [rules]="rules()"
                                  [disabled]="disabled()" [sentence]="sentence" [(ticked)]="ticked" />`,
})
class HostComponent {
  readonly attachments = signal<MailAttachment[] | null>(STANDARD);
  readonly limits: OutlookAddinDocumentLimits = o3().contextAll.data.documents;
  readonly rules = signal<RecordFileRules>(o3().contextAll.data.documents.actionItem);
  readonly disabled = signal(false);
  readonly sentence = PROJECT_FILES_SENTENCE;
  readonly ticked = signal<string[]>([]);
}

function setup() {
  const f = TestBed.createComponent(HostComponent);
  f.detectChanges();
  const el = f.nativeElement as HTMLElement;
  const box = (i: number) => el.querySelector(`#t-${i}`) as HTMLInputElement;
  const tick = (i: number, on = true) => { box(i).checked = on; box(i).dispatchEvent(new Event('change')); f.detectChanges(); };
  const text = (sel: string) => (el.querySelector(sel)?.textContent ?? '').replace(/\s+/g, ' ').trim();
  return { f, host: f.componentInstance, el, box, tick, text };
}

describe('AddinFileListComponent (WO-2026-13 O-5)', () => {
  it('an action item: accepted files can be ticked; the others are disabled with the reason, read by the box', () => {
    const { box, text } = setup();
    expect([0, 1, 2, 3, 4].map(i => box(i).disabled)).toEqual([false, false, true, true, true]);
    expect(box(0).checked).withContext('nothing is ticked at the start').toBeFalse();
    expect(box(2).getAttribute('aria-describedby')).toBe('t-2-why');
    expect(text('#t-2-why')).toContain('This file type is not accepted. Accepted: .pdf, .doc, .docx');
    expect(text('#t-3-why')).toBe('Larger than 10 MB, the most a file may be.');
    expect(text('#t-4-why')).toBe(ATTACHMENT_NOT_A_FILE_MESSAGE);
    expect(box(0).getAttribute('aria-describedby')).toBeNull();
    expect(text('label[for="t-0"]')).withContext('name and size apart for a screen reader').toBe('Floor plan phase 2.pdf, 2.3 MB');
    expect(text('#t-hint')).toBe('Only the files you tick are read from Outlook, when you press Create.');
  });

  it('ticked ids keep the e-mail order; unticking removes one', () => {
    const { host, tick } = setup();
    tick(1);
    tick(0);
    expect(host.ticked()).toEqual(['att-1', 'att-2']);
    tick(1, false);
    expect(host.ticked()).toEqual(['att-1']);
  });

  it('once the cap is ticked, the others say so and cannot be ticked', () => {
    const { host, f, box, tick, text } = setup();
    host.rules.set({ acceptsFiles: true, maxFiles: 1 });
    f.detectChanges();
    tick(0);
    expect(box(1).disabled).toBeTrue();
    expect(text('#t-1-why')).toBe('At most 1 files per action item.');
    expect(box(0).disabled).withContext('the ticked one can be unticked').toBeFalse();
    tick(0, false);
    expect(box(1).disabled).toBeFalse();
  });

  it('disabled while Create runs', () => {
    const { host, f, box } = setup();
    host.disabled.set(true);
    f.detectChanges();
    expect(box(0).disabled).toBeTrue();
  });

  it('a project (AM-3): a plain list with the sentence, no boxes', () => {
    const { host, f, el, text } = setup();
    host.rules.set(o3().contextAll.data.documents.project);
    f.detectChanges();
    expect(text('#t-sentence')).toBe(PROJECT_FILES_SENTENCE);
    expect(el.querySelectorAll('input[type="checkbox"]').length).toBe(0);
    expect(el.querySelectorAll('#t-list li').length).toBe(5);
  });

  it('no files, or a list Outlook did not give', () => {
    const { host, f, text } = setup();
    host.attachments.set([]);
    f.detectChanges();
    expect(text('#t-none')).toBe('The e-mail has no files.');
    host.attachments.set(null);
    f.detectChanges();
    expect(text('#t-unreadable')).toBe("The e-mail's files could not be read.");
  });
});
