import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { StagedFilesComponent } from './staged-files.component';

@Component({
  standalone: true,
  imports: [StagedFilesComponent],
  template: `<app-staged-files idPrefix="t" perWhat="decision" [max]="2" [disabled]="disabled()" [(files)]="files" />`,
})
class HostComponent {
  readonly files = signal<File[]>([]);
  readonly disabled = signal(false);
}

const file = (name: string) => new File(['x'], name);

// 2026-12-08: "Attach files" before the record exists (status update, new decision).
describe('StagedFilesComponent (2026-12-08)', () => {
  let fixture: ComponentFixture<HostComponent>;
  let el: HTMLElement;

  const input = () => el.querySelector<HTMLInputElement>('#t-attach')!;
  const text = (n: Element | null) => (n?.textContent ?? '').replace(/\s+/g, ' ').trim();

  function pick(...files: File[]): void {
    const dt = new DataTransfer();
    files.forEach(f => dt.items.add(f));
    input().files = dt.files;
    input().dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [HostComponent] }).compileComponents();
    fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    el = fixture.nativeElement;
  });

  it('labels the hidden file input with the visible button and describes the limits', () => {
    expect(el.querySelector('label')!.getAttribute('for')).toBe('t-attach');
    expect(text(el.querySelector('label'))).toBe('Attach files');
    expect(input().multiple).toBeTrue();
    expect(input().accept).toBe('.pdf,.doc,.docx,.xls,.xlsx,.ppt,.pptx');
    expect(input().getAttribute('aria-describedby')).toBe('t-attach-hint');
    expect(text(el.querySelector('#t-attach-hint'))).toBe('0 / 2 · PDF, Word, Excel, PowerPoint · max 10 MB each');
  });

  it('stages what passes the checks into the host, names what does not, and stops at the cap', () => {
    pick(file('a.pdf'), file('run.exe'));
    expect(fixture.componentInstance.files().map(f => f.name)).toEqual(['a.pdf']);
    expect(text(el.querySelector('[role="alert"]'))).toBe('Not attached — run.exe: only PDF, Word, Excel and PowerPoint files.');
    expect(input().value).toBe('');

    pick(file('b.docx'), file('c.pdf'));
    expect(fixture.componentInstance.files().map(f => f.name)).toEqual(['a.pdf', 'b.docx']);
    expect(text(el.querySelector('[role="alert"]'))).toBe('Not attached — c.pdf: at most 2 files per decision.');
    expect(input().disabled).toBeTrue();
    expect(el.querySelector('label')!.classList).toContain('disabled');
    expect(Array.from(el.querySelectorAll('.sf__name')).map(text)).toEqual(['a.pdf', 'b.docx']);
  });

  it('removes a staged file and puts focus back on the file input', async () => {
    pick(file('a.pdf'), file('b.pdf'));
    const remove = el.querySelector<HTMLButtonElement>('button[aria-label="Remove a.pdf"]')!;
    remove.click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(fixture.componentInstance.files().map(f => f.name)).toEqual(['b.pdf']);
    expect(el.querySelector('[role="alert"]')).toBeNull();
    expect(document.activeElement).toBe(input());
  });

  it('follows the host: cleared files disappear, disabled stops picking and removing', () => {
    pick(file('a.pdf'));
    fixture.componentInstance.disabled.set(true);
    fixture.detectChanges();
    expect(input().disabled).toBeTrue();
    expect(el.querySelector<HTMLButtonElement>('button[aria-label="Remove a.pdf"]')!.disabled).toBeTrue();

    fixture.componentInstance.files.set([]);
    fixture.detectChanges();
    expect(el.querySelector('.sf__list')).toBeNull();
  });
});
