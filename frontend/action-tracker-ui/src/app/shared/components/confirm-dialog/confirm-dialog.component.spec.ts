import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ConfirmDialogComponent } from './confirm-dialog.component';

@Component({
  standalone: true,
  imports: [ConfirmDialogComponent],
  template: `
    <app-confirm-dialog title="Plain" message="Nothing else." />
    <app-confirm-dialog title="With a field" message="Say why.">
      <label for="cd-spec-reason">Reason</label><input id="cd-spec-reason" />
    </app-confirm-dialog>
  `,
})
class HostComponent {}

describe('ConfirmDialogComponent — optional projected content (WO-2026-15 CM-2)', () => {
  afterEach(() => document.querySelectorAll('.modal-backdrop').forEach(e => e.remove()));

  it('draws a caller\'s extra content in the body after the message, and nothing extra for every other caller', () => {
    const f = TestBed.createComponent(HostComponent);
    f.detectChanges();
    const bodies = [...document.querySelectorAll<HTMLElement>('.modal .dialog-body')];
    const plain = bodies.find(b => b.textContent!.includes('Nothing else.'))!;
    const withField = bodies.find(b => b.textContent!.includes('Say why.'))!;
    expect([...plain.children].map(c => c.tagName)).toEqual(['P']);
    expect([...withField.children].map(c => c.tagName)).toEqual(['P', 'LABEL', 'INPUT']);
    expect(withField.querySelector('#cd-spec-reason')).toBe(document.getElementById('cd-spec-reason'));
    f.destroy();
    expect(document.getElementById('cd-spec-reason')).withContext('removed with the dialog').toBeNull();
  });
});
